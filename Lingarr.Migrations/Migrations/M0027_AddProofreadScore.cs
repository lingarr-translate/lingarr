using FluentMigrator;

namespace Lingarr.Migrations.Migrations;

[Migration(27)]
public class M0027_AddProofreadScore : Migration
{
    public override void Up()
    {
        Alter.Table("translation_requests")
            .AddColumn("proofread_changed_lines").AsInt32().Nullable()
            .AddColumn("proofread_checked_lines").AsInt32().Nullable();

        Alter.Table("translation_request_lines")
            .AddColumn("proofread_changed").AsBoolean().NotNullable().WithDefaultValue(false);
    }

    public override void Down()
    {
        if (Schema.Table("translation_request_lines").Column("proofread_changed").Exists())
        {
            Delete.Column("proofread_changed").FromTable("translation_request_lines");
        }

        if (Schema.Table("translation_requests").Column("proofread_checked_lines").Exists())
        {
            Delete.Column("proofread_checked_lines").FromTable("translation_requests");
        }

        if (Schema.Table("translation_requests").Column("proofread_changed_lines").Exists())
        {
            Delete.Column("proofread_changed_lines").FromTable("translation_requests");
        }
    }
}
