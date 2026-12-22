using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Modules.Messaging.Abstraction.Enum;
using Aizen.Modules.Messaging.Application.Query.GetMyConversationByContext;
using Aizen.Modules.Messaging.Domain.Entities.Conversation;
using Aizen.Modules.Messaging.Domain.Interface.Repository;
using Aizen.Modules.Messaging.Application.Command.EnsureConversation;
using Aizen.Modules.Messaging.Repository.Persistence;
using Aizen.Modules.Messaging.Repository.Repositories;
using Aizen.Modules.Messaging.Repository.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Aizen.Modules.Messaging.Application.UnitTests;

public sealed class MyConversationTests
{
    private readonly IConversationRepository _repo = Substitute.For<IConversationRepository>();
    private readonly GetMyConversationByContextQuery _query = new(MessagingContextType.ServiceRequest, 42);
    private readonly ConversationEntity _thread = ConversationEntity.Create(MessagingContextType.ServiceRequest, 42, "Dock");
    private readonly ConversationParticipantEntity _member =
        ConversationParticipantEntity.Create(1, 17, "Owner", MessagingParticipantRole.Owner);

    public MyConversationTests()
    {
        _thread.AddParticipant(_member);
        _repo.GetByContextWithMessagesAsync(_query.ContextType, _query.ContextId, default).Returns(_thread);
    }

    private GetMyConversationByContextQueryHandler Reader(long userId, IConversationRepository? repository = null)
    {
        var info = Substitute.For<IAizenInfoAccessor>();
        info.UserInfoAccessor.UserInfo.Returns(new AizenUserInfo { UserId = userId });
        return new(repository ?? _repo, info);
    }

    [Fact]
    public async Task AbsentThreadHasNoDetail()
    {
        _repo.GetByContextWithMessagesAsync(_query.ContextType, _query.ContextId, default)
            .Returns((ConversationEntity?)null);
        Assert.Null(await Reader(17).Handle(_query, default));
    }

    [Fact]
    public async Task UnrelatedReaderCannotDistinguishExistingThread()
        => Assert.Null(await Reader(18).Handle(_query, default));

    [Fact]
    public async Task FormerMemberHasNoDetail()
    {
        _member.Leave();
        Assert.Null(await Reader(17).Handle(_query, default));
    }

    [Fact]
    public async Task ActiveMemberKeepsOriginalDetail()
        => Assert.Equal("Dock", (await Reader(17).Handle(_query, default))?.Conversation.Title);

    [Fact]
    public async Task StoreFailureIsNotAbsence()
    {
        _repo.GetByContextWithMessagesAsync(_query.ContextType, _query.ContextId, default)
            .Returns(Task.FromException<ConversationEntity?>(new TimeoutException()));
        await Assert.ThrowsAsync<TimeoutException>(() => Reader(17).Handle(_query, default));
    }

    [Fact]
    public async Task MobileEnsureAfterAcceptanceLetsOnlyWinningProviderReadOwnerMessageBeforeJobStarts()
    {
        await using var db = new MessagingDbContext(new DbContextOptionsBuilder<MessagingDbContext>()
            .UseSqlite("Data Source=:memory:").Options);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        await db.Database.ExecuteSqlRawAsync("""
            ATTACH DATABASE ':memory:' AS servicerequest;
            ATTACH DATABASE ':memory:' AS public;
            CREATE TABLE public.UserProfiles (UserId INTEGER, FirstName TEXT, LastName TEXT, CompanyName TEXT);
            CREATE TABLE servicerequest.service_request_offers
                (ServiceRequestId INTEGER, ProviderUserId INTEGER, Status INTEGER, AcceptedAt TEXT);
            INSERT INTO servicerequest.service_request_offers VALUES (42, 18, 2, NULL), (42, 19, 2, NULL);
            """);
        _thread.AddMessage(ConversationMessageEntity.Create(0, 18, "Provider", MessagingParticipantRole.Provider,
            "OFFER_RECEIVED", MessageType.StatusChange));
        db.Conversations.Add(_thread);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var repo = new ConversationRepository(db);
        var ensure = new EnsureServiceRequestConversationCommandHandler(db, new MessagingUserNameResolver(db),
            NullLogger<EnsureServiceRequestConversationCommandHandler>.Instance);
        var command = new EnsureServiceRequestConversationCommand(42);
        await ensure.Handle(command, default);
        Assert.Null(await Reader(18, repo).Handle(_query, default));

        // The lifecycle consumer ran before the accepted offer became visible.
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE servicerequest.service_request_offers SET Status = 4 WHERE ProviderUserId = 18");
        var result = await ensure.Handle(command, default);
        Assert.Equal(_thread.Id, result!.ConversationId);
        Assert.False(result.Created);
        db.ConversationMessages.Add(ConversationMessageEntity.Create(_thread.Id, 17, "Owner",
            MessagingParticipantRole.Owner, "When can you arrive?"));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var detail = await Reader(18, repo).Handle(_query, default);
        Assert.NotNull(detail);
        Assert.Contains(detail.Conversation.Messages, m => m.SenderRole == "Owner" && m.Content == "When can you arrive?");
        Assert.Null(await Reader(19, repo).Handle(_query, default));

        await ensure.Handle(command, default);
        Assert.Equal(1, await repo.CountForParticipantAsync(18, _query.ContextType));
        Assert.Equal(0, await repo.CountForParticipantAsync(19, _query.ContextType));
        Assert.Single(await db.ConversationParticipants.Where(p => p.Role == MessagingParticipantRole.Provider).ToListAsync());
    }
}
