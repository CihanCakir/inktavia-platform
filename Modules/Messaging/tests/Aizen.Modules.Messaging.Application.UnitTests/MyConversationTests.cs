using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Modules.Messaging.Abstraction.Enum;
using Aizen.Modules.Messaging.Application.Query.GetMyConversationByContext;
using Aizen.Modules.Messaging.Domain.Entities.Conversation;
using Aizen.Modules.Messaging.Domain.Interface.Repository;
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

    private GetMyConversationByContextQueryHandler Reader(long userId)
    {
        var info = Substitute.For<IAizenInfoAccessor>();
        info.UserInfoAccessor.UserInfo.Returns(new AizenUserInfo { UserId = userId });
        return new(_repo, info);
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
}
