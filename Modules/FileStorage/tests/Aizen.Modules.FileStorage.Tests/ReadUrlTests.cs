using Aizen.Core.CQRS.Abstraction;
using Aizen.Core.Infrastructure.Api;
using Aizen.Modules.FileStorage.Abstraction.Dto.Access;
using Aizen.Modules.FileStorage.Application.Commands.CreateReadUrl;
using Aizen.Modules.FileStorage.Controller.V1.File;
using Aizen.Modules.FileStorage.Domain.Interface.Repository;
using Aizen.Modules.FileStorage.Domain.Interface.Service;
using Aizen.Modules.FileStorage.Repository.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;

namespace Aizen.Modules.FileStorage.Tests;

public class ReadUrlTests
{
    [Fact]
    public async Task MissingGuidStopsBeforeSigning()
    {
        var access = Substitute.For<IFileAccessService>();
        var handler = new CreateReadUrlCommandHandler(access, Substitute.For<IFileRepository>(), null!);
        Assert.Null(await handler.Handle(new CreateReadUrlCommand { FileId = Guid.NewGuid() }, default));
        Assert.Empty(access.ReceivedCalls());
    }

    [Fact]
    public async Task DisappearedBeforeSigningDoesNotIssueUrl()
    {
        var storage = Substitute.For<IObjectStorageProvider>();
        var service = new FileAccessService(Substitute.For<IFileRepository>(), storage);
        Assert.Null(await service.CreateReadUrlAsync(5, TimeSpan.FromMinutes(1), 12));
        Assert.Empty(storage.ReceivedCalls());
    }

    [Fact]
    public async Task ControllerMapsAbsenceTo404AndPreservesSuccess()
    {
        var processor = Substitute.For<IAizenCQRSProcessor>();
        var controller = new FileAccessController(new HttpContextAccessor(), processor);
        var id = Guid.NewGuid();
        object absent = await controller.CreateReadUrl(id, new());
        Assert.IsType<NotFoundResult>(Assert.IsType<ActionResult<AizenApiResponse<FileAccessUrlDto?>>>(absent).Result);
        processor.ProcessAsync<FileAccessUrlDto>(Arg.Any<CreateReadUrlCommand>(), default)
            .Returns(new FileAccessUrlDto { FileId = id });
        object success = await controller.CreateReadUrl(id, new());
        Assert.NotNull(Assert.IsType<ActionResult<AizenApiResponse<FileAccessUrlDto?>>>(success).Value);
    }
}
