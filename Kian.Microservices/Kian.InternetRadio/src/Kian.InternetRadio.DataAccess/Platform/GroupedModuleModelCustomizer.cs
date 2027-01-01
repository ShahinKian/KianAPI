using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Kian.InternetRadio.DataAccess.Platform;

// Registered only in grouped mode. EF creates a distinct internal service provider
// for the replacement, so its model cache cannot mix legacy and grouped models.
internal sealed class GroupedModuleModelCustomizer : RelationalModelCustomizer
{
    public GroupedModuleModelCustomizer(ModelCustomizerDependencies dependencies) : base(dependencies) { }

    public override void Customize(ModelBuilder modelBuilder, DbContext context)
    {
        base.Customize(modelBuilder, context);
        modelBuilder.HasDefaultSchema(ModuleDatabaseLayout.SchemaFor(context.GetType()));
    }
}
