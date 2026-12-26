using System;
using CnGalWebSite.APIServer.Infrastructure;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CnGalWebSite.APIServer.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261226000000_HomeBannerSchedule")]
public partial class HomeBannerSchedule : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>("GameEntryId", "Carousels", type: "int", nullable: true);
        migrationBuilder.AddColumn<long>("SourceExamineId", "Carousels", type: "bigint", nullable: true);
        migrationBuilder.AddColumn<DateTime>("PublishAt", "Carousels", type: "datetime(6)", nullable: true);
        migrationBuilder.AddColumn<DateTime>("PinStartAt", "Carousels", type: "datetime(6)", nullable: true);
        migrationBuilder.AddColumn<DateTime>("PinEndAt", "Carousels", type: "datetime(6)", nullable: true);
        migrationBuilder.CreateIndex("IX_Carousels_SourceExamineId", "Carousels", "SourceExamineId", unique: true);
        migrationBuilder.CreateIndex("IX_Carousels_GameEntryId_PublishAt", "Carousels", new[] { "GameEntryId", "PublishAt" }, unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex("IX_Carousels_SourceExamineId", "Carousels");
        migrationBuilder.DropIndex("IX_Carousels_GameEntryId_PublishAt", "Carousels");
        migrationBuilder.DropColumn("GameEntryId", "Carousels");
        migrationBuilder.DropColumn("SourceExamineId", "Carousels");
        migrationBuilder.DropColumn("PublishAt", "Carousels");
        migrationBuilder.DropColumn("PinStartAt", "Carousels");
        migrationBuilder.DropColumn("PinEndAt", "Carousels");
    }
}
