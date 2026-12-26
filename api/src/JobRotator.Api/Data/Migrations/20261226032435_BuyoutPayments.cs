using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobRotator.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261226032435_BuyoutPayments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_payments_kind",
            table: "payments");

        migrationBuilder.AddColumn<bool>(
            name: "cancel_at_period_end",
            table: "subscriptions",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "funded_at",
            table: "buyouts",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "ck_payments_kind",
            table: "payments",
            sql: "kind IN ('advert', 'membership', 'buyout')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_payments_kind",
            table: "payments");

        migrationBuilder.DropColumn(
            name: "cancel_at_period_end",
            table: "subscriptions");

        migrationBuilder.DropColumn(
            name: "funded_at",
            table: "buyouts");

        migrationBuilder.AddCheckConstraint(
            name: "ck_payments_kind",
            table: "payments",
            sql: "kind IN ('advert', 'membership')");
    }
}
