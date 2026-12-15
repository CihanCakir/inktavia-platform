using Aizen.Core.Common.Abstraction.Settings;
using Aizen.Core.Data.Mongo;
using Microsoft.Extensions.Options;

namespace Aizen.Modules.Trust.Repository.Persistence;

[DocumentationInfo("Trust MongoDB context", "MongoDB context for the trust read-side documents.")]
public sealed class TrustMongoDbContext : AizenMongoContext
{
    public TrustMongoDbContext(IOptions<DatabaseSettings> option)
        : base(option)
    {
    }

    protected override string ConfigurationKey => "TrustMongo";
}
