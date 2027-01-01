using Microsoft.Data.SqlClient;
using Kian.DatabaseMigrator;

try
{
    var options = MigratorOptions.Parse(args);
    if (options.Help)
    {
        await Console.Out.WriteLineAsync("Kian.DatabaseMigrator [--prefix KianStagingLocal] [--grouped --prefix KianStagingGroupedLocal] [--apply --confirm-prefix PREFIX] [--allow-remote] [--trust-server-certificate] [--self-test]");
        await Console.Out.WriteLineAsync("Read credentials only from KIAN_MIGRATOR_CONNECTION or ConnectionStrings__DefaultConnection. Plan is the default.");
        return 0;
    }
    var modules = MigrationCatalog.Read(options.Prefix, options.Grouped);
    foreach (var module in modules)
        await Console.Out.WriteLineAsync($"{module.Context}: {module.Database}{(module.Schema is null ? "" : "." + module.Schema)} ({module.Migrations.Count} migrations)");
    if (options.SelfTest)
    {
        MigratorSelfTest.Run(modules);
        await Console.Out.WriteLineAsync("Embedded migration catalog and safety fixtures passed.");
        return 0;
    }
    if (!options.Apply)
    {
        await Console.Out.WriteLineAsync("Plan only. No SQL connections or writes.");
        return 0;
    }
    var connection = options.CreateConnection();
    await DatabaseMigrationRunner.ApplyAsync(connection, modules);
    await Console.Out.WriteLineAsync("All module migration journals verified.");
    return 0;
}
catch (SqlException exception)
{
    // Exception messages can include database names, connection identifiers or SQL text.
    await Console.Error.WriteLineAsync($"SQL migration stopped (SQL error {exception.Number}). Inspect the journal before retrying.");
    return 1;
}
catch (InvalidOperationException exception)
{
    await Console.Error.WriteLineAsync(exception.Message);
    return 1;
}
catch (ArgumentException)
{
    await Console.Error.WriteLineAsync("Invalid arguments or SQL connection configuration.");
    return 1;
}
