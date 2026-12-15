using Aizen.Core.Common.Abstraction.Settings;
using Aizen.Core.Data.Mongo;
using Microsoft.Extensions.Options;

namespace Aizen.Modules.MarineIntelligence.Repository.Persistence;

[DocumentationInfo("MarineIntelligence MongoDB context", "MongoDB context for the marineintelligence read-side documents.")]
public sealed class MarineIntelligenceMongoDbContext : AizenMongoContext
{
    public MarineIntelligenceMongoDbContext(IOptions<DatabaseSettings> option)
        : base(option)
    {
    }

    protected override string ConfigurationKey => "MarineIntelligenceMongo";
}
