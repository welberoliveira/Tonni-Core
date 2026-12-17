using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace Tonni.Infrastructure.Migrations;

[DbContext(typeof(TonniDb))]
[Migration("20261128163000_EsocialQueueScope")]
public sealed class EsocialQueueScope : Migration
{
    private const string Worker = "current_user::text ~ '^tonni_[a-z_]+_worker$'";
    private const string Branches = "company_id = nullif(current_setting('tonni.company', true), '')::uuid AND branch_id::text = any(string_to_array(current_setting('tonni.branches', true), ','))";

    protected override void Up(MigrationBuilder builder)
    {
        const string policy = $"({Branches} AND (kind NOT LIKE 'esocial.%' OR branch_id::text = current_setting('tonni.clinical_branch', true))) OR ({Worker})";
        builder.Sql("ALTER POLICY dispatch_scope ON fila USING (" + policy + ") WITH CHECK (" + policy + ")");
    }

    protected override void Down(MigrationBuilder builder) =>
        builder.Sql($"ALTER POLICY dispatch_scope ON fila USING (({Branches}) OR ({Worker})) WITH CHECK (({Branches}) OR ({Worker}))");
}
