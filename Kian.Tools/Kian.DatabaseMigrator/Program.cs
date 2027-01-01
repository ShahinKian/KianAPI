using Microsoft.Data.SqlClient;
using Kian.DatabaseMigrator;

try
{
    var options = MigratorOptions.Parse(args);
    if (options.Help)
    {
        Console.WriteLine("Kian.DatabaseMigrator [--prefix KianStagingLocal] [--apply --confirm-prefix PREFIX] [--allow-remote] [--trust-server-certificate] [--self-test]");
        Console.WriteLine("Read credentials only from KIAN_MIGRATOR_CONNECTION or ConnectionStrings__DefaultConnection. Plan is the default.");
        return 0;
    }
    var modules = MigrationCatalog.Read(options.Prefix);
    foreach (var module in modules)
        Console.WriteLine($"{module.Context}: {module.Database} ({module.Migrations.Count} migrations)");
    if (options.SelfTest)
    {
        MigratorSelfTest.Run(modules);
        Console.WriteLine("Embedded migration catalog and safety fixtures passed.");
        return 0;
    }
    if (!options.Apply)
    {
        Console.WriteLine("Plan only. No SQL connections or writes.");
        return 0;
    }
    var connection = options.CreateConnection();
    await DatabaseMigrationRunner.ApplyAsync(connection, modules);
    Console.WriteLine("All module migration journals verified.");
    return 0;
}
catch (SqlException exception)
{
    // Exception messages can include database names, connection identifiers or SQL text.
    Console.Error.WriteLine($"SQL migration stopped (SQL error {exception.Number}). Inspect the journal before retrying.");
    return 1;
}
catch (InvalidOperationException exception)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}
catch (ArgumentException)
{
    Console.Error.WriteLine("Invalid arguments or SQL connection configuration.");
    return 1;
}
