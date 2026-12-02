using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Kian.InternetRadio.DataAccess.Context;

namespace Kian.InternetRadio.DataAccess.Migrations;

[DbContext(typeof(RadioDbContext))]
[Migration("20261202000100_TenantMembership")]
public sealed class TenantMembership : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(name: "UserId", table: "CompanyUser", type: "bigint", nullable: true);
        migrationBuilder.AddColumn<string>(name: "TenantRole", table: "CompanyUser", type: "nvarchar(20)",
            maxLength: 20, nullable: false, defaultValue: "Viewer");
        migrationBuilder.CreateIndex(name: "IX_CompanyUser_CompanyId_UserId", table: "CompanyUser",
            columns: new[] { "CompanyId", "UserId" }, unique: true, filter: "[UserId] IS NOT NULL");
        // Legacy usernames are deliberately not trusted as immutable identity IDs.
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(name: "IX_CompanyUser_CompanyId_UserId", table: "CompanyUser");
        migrationBuilder.DropColumn(name: "TenantRole", table: "CompanyUser");
        migrationBuilder.DropColumn(name: "UserId", table: "CompanyUser");
    }
}
