using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Kian.InternetRadio.DataAccess.Context;

namespace Kian.InternetRadio.DataAccess.Migrations;

[DbContext(typeof(RadioDbContext))]
[Migration("20270101000100_TenantModuleAccess")]
public sealed class TenantModuleAccess : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(name: "ModuleMask", table: "Company", type: "int", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "ModuleMask", table: "Company");
    }
}
