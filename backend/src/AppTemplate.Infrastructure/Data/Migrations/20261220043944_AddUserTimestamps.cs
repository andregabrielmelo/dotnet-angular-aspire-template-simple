using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AppTemplate.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261220043944_AddUserTimestamps : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<DateTimeOffset>(
            name: "created_at_utc",
            table: "users",
            type: "timestamp with time zone",
            nullable: false,
            oldClrType: typeof(DateTimeOffset),
            oldType: "timestamp with time zone",
            oldDefaultValueSql: "now()"
        );

        // Nullable first, so existing profiles get their creation time instead of a default the
        // model doesn't have.
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "updated_at_utc",
            table: "users",
            type: "timestamp with time zone",
            nullable: true
        );

        migrationBuilder.Sql("UPDATE users SET updated_at_utc = created_at_utc;");

        migrationBuilder.AlterColumn<DateTimeOffset>(
            name: "updated_at_utc",
            table: "users",
            type: "timestamp with time zone",
            nullable: false,
            oldClrType: typeof(DateTimeOffset),
            oldType: "timestamp with time zone",
            oldNullable: true
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "updated_at_utc", table: "users");

        migrationBuilder.AlterColumn<DateTimeOffset>(
            name: "created_at_utc",
            table: "users",
            type: "timestamp with time zone",
            nullable: false,
            defaultValueSql: "now()",
            oldClrType: typeof(DateTimeOffset),
            oldType: "timestamp with time zone"
        );
    }
}
