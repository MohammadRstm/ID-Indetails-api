using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ID_Indetails.api.Data.Migrations
{
    /// <inheritdoc />
    public partial class LeadSearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "lead_objectives",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    code = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    market = table.Column<string>(type: "char(2)", fixedLength: true, maxLength: 2, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    language = table.Column<string>(type: "varchar(8)", maxLength: 8, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    dialect = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    city = table.Column<string>(type: "varchar(80)", maxLength: 80, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    category = table.Column<string>(type: "varchar(60)", maxLength: 60, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    window = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    intent = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    brief = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    queries = table.Column<string>(type: "json", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    active = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    high_value = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    needs_review = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    updated_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lead_objectives", x => x.id);
                    table.CheckConstraint("ck_lead_objectives_intent", "`intent` IN ('explicit', 'indirect', 'prospect', 'none')");
                    table.CheckConstraint("ck_lead_objectives_window", "`window` IN ('signal', 'tender')");
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "lead_search_settings",
                columns: table => new
                {
                    id = table.Column<byte>(type: "tinyint unsigned", nullable: false),
                    description = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    services = table.Column<string>(type: "json", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    project_types = table.Column<string>(type: "json", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    markets = table.Column<string>(type: "json", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ideal_clients = table.Column<string>(type: "json", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    exclusions = table.Column<string>(type: "json", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    signals = table.Column<string>(type: "json", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    pages_to_check = table.Column<int>(type: "int", nullable: false),
                    updated_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    updated_by_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lead_search_settings", x => x.id);
                    table.CheckConstraint("ck_lead_search_settings_pages_to_check", "`pages_to_check` BETWEEN 1 AND 100");
                    table.CheckConstraint("ck_lead_search_settings_single_row", "`id` = 1");
                    table.ForeignKey(
                        name: "fk_lead_search_settings_users_updated_by_id",
                        column: x => x.updated_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "leads",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    url = table.Column<string>(type: "varchar(2048)", maxLength: 2048, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    url_key = table.Column<string>(type: "varchar(2048)", maxLength: 2048, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    url_hash = table.Column<string>(type: "char(64)", fixedLength: true, maxLength: 64, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    organisation = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    private_person = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    description = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    service = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    market = table.Column<string>(type: "char(2)", fixedLength: true, maxLength: 2, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    city = table.Column<string>(type: "varchar(80)", maxLength: 80, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    language = table.Column<string>(type: "varchar(8)", maxLength: 8, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    stage = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    intent = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    label = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    label_reason = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    published_on = table.Column<DateOnly>(type: "date", nullable: true),
                    date_source = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    deadline = table.Column<DateOnly>(type: "date", nullable: true),
                    score = table.Column<decimal>(type: "decimal(5,1)", precision: 5, scale: 1, nullable: false),
                    status = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    client_id = table.Column<long>(type: "bigint", nullable: true),
                    client_match = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    note = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    decided_by_id = table.Column<long>(type: "bigint", nullable: true),
                    decided_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    looked_into_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    deeper_look_note = table.Column<string>(type: "text", maxLength: 255, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    checked_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    updated_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_leads", x => x.id);
                    table.CheckConstraint("ck_leads_client_match", "`client_match` IN ('existing', 'possible')");
                    table.CheckConstraint("ck_leads_date_source", "`date_source` IN ('page', 'estimated')");
                    table.CheckConstraint("ck_leads_intent", "`intent` IN ('explicit', 'indirect', 'prospect', 'none')");
                    table.CheckConstraint("ck_leads_label", "`label` IN ('qualified_explicit', 'qualified_indirect', 'prospect_only', 'expired', 'irrelevant', 'unverifiable', 'fabricated')");
                    table.CheckConstraint("ck_leads_private_person_unnamed", "NOT `private_person` OR `organisation` IS NULL");
                    table.CheckConstraint("ck_leads_score", "`score` BETWEEN 0 AND 100");
                    table.CheckConstraint("ck_leads_service", "`service` IN ('architecture', 'interior', 'landscape', 'construction', 'supervision', 'renovation', 'consultancy', 'other')");
                    table.CheckConstraint("ck_leads_stage", "`stage` IN ('idea', 'planning', 'permit', 'tender', 'construction', 'completed', 'unknown')");
                    table.CheckConstraint("ck_leads_status", "`status` IN ('new', 'shortlisted', 'dismissed')");
                    table.ForeignKey(
                        name: "fk_leads_clients_client_id",
                        column: x => x.client_id,
                        principalTable: "clients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_leads_users_decided_by_id",
                        column: x => x.decided_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "research_costs",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    service = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    provider = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    purpose = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    model = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    input_tokens = table.Column<int>(type: "int", nullable: false),
                    output_tokens = table.Column<int>(type: "int", nullable: false),
                    cache_read_tokens = table.Column<int>(type: "int", nullable: false),
                    cache_write_tokens = table.Column<int>(type: "int", nullable: false),
                    web_searches = table.Column<int>(type: "int", nullable: false),
                    web_fetches = table.Column<int>(type: "int", nullable: false),
                    units = table.Column<int>(type: "int", nullable: false),
                    cost_usd = table.Column<decimal>(type: "decimal(12,6)", precision: 12, scale: 6, nullable: false),
                    estimated = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    search_id = table.Column<long>(type: "bigint", nullable: true),
                    occurred_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_research_costs", x => x.id);
                    table.CheckConstraint("ck_research_costs_cost_non_negative", "`cost_usd` >= 0");
                    table.CheckConstraint("ck_research_costs_provider", "`provider` IN ('anthropic', 'exa')");
                    table.CheckConstraint("ck_research_costs_service", "`service` IN ('lead_search')");
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "research_sources",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    domain = table.Column<string>(type: "varchar(253)", maxLength: 253, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    may_read = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    may_quote = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    reason = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    created_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    updated_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_research_sources", x => x.id);
                    table.CheckConstraint("ck_research_sources_quote_needs_read", "`may_read` OR NOT `may_quote`");
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "lead_search_runs",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    kind = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    lead_id = table.Column<long>(type: "bigint", nullable: true),
                    started_by_id = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    stop_reason = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    estimate_usd = table.Column<decimal>(type: "decimal(12,6)", precision: 12, scale: 6, nullable: false),
                    cap_usd = table.Column<decimal>(type: "decimal(12,6)", precision: 12, scale: 6, nullable: false),
                    spent_usd = table.Column<decimal>(type: "decimal(12,6)", precision: 12, scale: 6, nullable: false),
                    objectives = table.Column<int>(type: "int", nullable: false),
                    approach_a = table.Column<int>(type: "int", nullable: false),
                    results = table.Column<int>(type: "int", nullable: false),
                    kept = table.Column<int>(type: "int", nullable: false),
                    @checked = table.Column<int>(name: "checked", type: "int", nullable: false),
                    qualified = table.Column<int>(type: "int", nullable: false),
                    cancel_requested = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    queued_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    started_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    finished_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lead_search_runs", x => x.id);
                    table.CheckConstraint("ck_lead_search_runs_amounts_non_negative", "`estimate_usd` >= 0 AND `cap_usd` >= 0 AND `spent_usd` >= 0");
                    table.CheckConstraint("ck_lead_search_runs_kind", "`kind` IN ('search', 'deeper_look')");
                    table.CheckConstraint("ck_lead_search_runs_lead_with_deeper_look", "(`kind` = 'deeper_look') = (`lead_id` IS NOT NULL)");
                    table.CheckConstraint("ck_lead_search_runs_status", "`status` IN ('queued', 'running', 'completed', 'failed', 'cancelled', 'interrupted')");
                    table.CheckConstraint("ck_lead_search_runs_stop_reason", "`stop_reason` IN ('search_cap', 'month_cap', 'provider_unavailable', 'provider_refused')");
                    table.ForeignKey(
                        name: "fk_lead_search_runs_leads_lead_id",
                        column: x => x.lead_id,
                        principalTable: "leads",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_lead_search_runs_users_started_by_id",
                        column: x => x.started_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "lead_evidence",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    lead_id = table.Column<long>(type: "bigint", nullable: false),
                    field = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    quote = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    page_url = table.Column<string>(type: "varchar(2048)", maxLength: 2048, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    confirmed = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    source = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    run_id = table.Column<long>(type: "bigint", nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lead_evidence", x => x.id);
                    table.CheckConstraint("ck_lead_evidence_source", "`source` IN ('check', 'deeper_look')");
                    table.ForeignKey(
                        name: "fk_lead_evidence_lead_search_runs_run_id",
                        column: x => x.run_id,
                        principalTable: "lead_search_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_lead_evidence_leads_lead_id",
                        column: x => x.lead_id,
                        principalTable: "leads",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "lead_hits",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    lead_id = table.Column<long>(type: "bigint", nullable: false),
                    run_id = table.Column<long>(type: "bigint", nullable: false),
                    objective_id = table.Column<long>(type: "bigint", nullable: false),
                    approach = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lead_hits", x => x.id);
                    table.CheckConstraint("ck_lead_hits_approach", "`approach` IN ('exa_search', 'claude_search')");
                    table.ForeignKey(
                        name: "fk_lead_hits_lead_objectives_objective_id",
                        column: x => x.objective_id,
                        principalTable: "lead_objectives",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_lead_hits_lead_search_runs_run_id",
                        column: x => x.run_id,
                        principalTable: "lead_search_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_lead_hits_leads_lead_id",
                        column: x => x.lead_id,
                        principalTable: "leads",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.InsertData(
                table: "domains",
                columns: new[] { "code", "name" },
                values: new object[] { "leads", "Lead Search" });

            migrationBuilder.InsertData(
                table: "permissions",
                columns: new[] { "code", "description", "domain_code" },
                values: new object[,]
                {
                    { "lead_search:run", "Start lead searches and deeper looks, which spend money; edit the search profile and objectives; decide on leads", "leads" },
                    { "lead_search:view", "See the leads Lead Search found, their quotes, the searches and what they cost", "leads" }
                });

            migrationBuilder.InsertData(
                table: "role_permissions",
                columns: new[] { "permission_code", "role_code" },
                values: new object[,]
                {
                    { "lead_search:run", "super_admin" },
                    { "lead_search:view", "super_admin" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_lead_evidence_lead_id",
                table: "lead_evidence",
                column: "lead_id");

            migrationBuilder.CreateIndex(
                name: "ix_lead_evidence_run_id",
                table: "lead_evidence",
                column: "run_id");

            migrationBuilder.CreateIndex(
                name: "ix_lead_hits_lead_id_run_id_objective_id_approach",
                table: "lead_hits",
                columns: new[] { "lead_id", "run_id", "objective_id", "approach" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lead_hits_objective_id_run_id",
                table: "lead_hits",
                columns: new[] { "objective_id", "run_id" });

            migrationBuilder.CreateIndex(
                name: "ix_lead_hits_run_id",
                table: "lead_hits",
                column: "run_id");

            migrationBuilder.CreateIndex(
                name: "ix_lead_objectives_code",
                table: "lead_objectives",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lead_search_runs_lead_id",
                table: "lead_search_runs",
                column: "lead_id");

            migrationBuilder.CreateIndex(
                name: "ix_lead_search_runs_queued_at",
                table: "lead_search_runs",
                column: "queued_at");

            migrationBuilder.CreateIndex(
                name: "ix_lead_search_runs_started_by_id",
                table: "lead_search_runs",
                column: "started_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_lead_search_runs_status",
                table: "lead_search_runs",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_lead_search_settings_updated_by_id",
                table: "lead_search_settings",
                column: "updated_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_leads_client_id",
                table: "leads",
                column: "client_id");

            migrationBuilder.CreateIndex(
                name: "ix_leads_deadline",
                table: "leads",
                column: "deadline");

            migrationBuilder.CreateIndex(
                name: "ix_leads_decided_by_id",
                table: "leads",
                column: "decided_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_leads_status_label",
                table: "leads",
                columns: new[] { "status", "label" });

            migrationBuilder.CreateIndex(
                name: "ix_leads_url_hash",
                table: "leads",
                column: "url_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_research_costs_service_occurred_at",
                table: "research_costs",
                columns: new[] { "service", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_research_costs_service_search_id",
                table: "research_costs",
                columns: new[] { "service", "search_id" });

            migrationBuilder.CreateIndex(
                name: "ix_research_sources_domain",
                table: "research_sources",
                column: "domain",
                unique: true);

            // the sites research services may not read: they need a sign-in, or their terms forbid collecting from them
            migrationBuilder.Sql(
                """
                INSERT INTO `research_sources` (`domain`, `may_read`, `may_quote`, `reason`, `created_at`, `updated_at`) VALUES
                    ('facebook.com', FALSE, FALSE, 'Needs a sign-in to read most pages, and Meta''s terms forbid collecting from it automatically.', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('instagram.com', FALSE, FALSE, 'Needs a sign-in to read most pages, and Meta''s terms forbid collecting from it automatically.', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('linkedin.com', FALSE, FALSE, 'Needs a sign-in to read, and its terms forbid collecting from it automatically.', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('reddit.com', FALSE, FALSE, 'Its terms forbid collecting from it automatically without its permission.', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('tiktok.com', FALSE, FALSE, 'Needs its app or a sign-in to read, and its terms forbid collecting from it automatically.', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('twitter.com', FALSE, FALSE, 'X''s former address: needs a sign-in to read, and its terms forbid collecting from it automatically.', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('x.com', FALSE, FALSE, 'Needs a sign-in to read, and its terms forbid collecting from it automatically.', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3));
                """);

            // the company profile from the Stage 0 pilot: what the company offers and where, with no names, money or contacts
            migrationBuilder.Sql(
                """
                INSERT INTO `lead_search_settings` (`id`, `description`, `services`, `project_types`, `markets`, `ideal_clients`, `exclusions`, `signals`, `pages_to_check`, `updated_at`, `updated_by_id`) VALUES
                    (1, 'An architecture, interior design and construction company based in Lebanon, working in West and Central Africa and the Gulf.', '["architectural design","interior design","landscape","construction and execution","site supervision","renovation"]', '["villas","residences","hotels","restaurants","commercial","mixed-use"]', '[{"code":"LB","name":"Lebanon","languages":["ar","fr","en"]},{"code":"GH","name":"Ghana","languages":["en"]},{"code":"LR","name":"Liberia","languages":["en"]},{"code":"SL","name":"Sierra Leone","languages":["en"]},{"code":"CG","name":"Republic of the Congo","languages":["fr"]},{"code":"SA","name":"Saudi Arabia","languages":["ar","en"]},{"code":"AE","name":"United Arab Emirates","languages":["ar","en"]},{"code":"QA","name":"Qatar","languages":["ar","en"]},{"code":"OM","name":"Oman","languages":["ar","en"]},{"code":"IQ","name":"Iraq (Kurdistan region)","languages":["ar","en"]}]', '["private owners building or renovating a house or villa","real estate developers","hotel, restaurant and retail owners","companies building offices or headquarters","public and donor-funded buildings (schools, clinics, reconstruction)","main contractors who need a design or finishing partner"]', '["roads, bridges, dams and other civil infrastructure","MEP-only and supply-only contracts","work in countries outside the market list","job adverts for individual architects or engineers","companies that only sell building materials"]', '["an explicit request for an architect, designer or contractor","a tender or a call for expressions of interest","an announced project at its idea, planning, permit or tender stage","a funding or land announcement","a developer launching a project","a call for a partner or a subcontractor"]', 50, UTC_TIMESTAMP(3), NULL);
                """);

            // the pilot's 72 objectives. Approach A runs on the three high-value ones; the twelve social probes (SP-*) stay
            // off, since Lead Search reads no social media; the Arabic ones wait for a native speaker's review.
            migrationBuilder.Sql(
                """
                INSERT INTO `lead_objectives` (`code`, `market`, `language`, `dialect`, `city`, `category`, `window`, `intent`, `brief`, `queries`, `active`, `high_value`, `needs_review`, `created_at`, `updated_at`) VALUES
                    ('AR-01', 'LB', 'ar', TRUE, NULL, 'Request', 'signal', 'explicit', 'بدي مهندس معماري يصمّملي بيت بالجبل، حدا بيعرف حدا منيح؟', '["بدي مهندس معماري يصمّملي بيت بالجبل، حدا بيعرف حدا منيح؟","مهندس معماري تصميم بيت بالجبل لبنان أفضل مكتب هندسة معمارية"]', TRUE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('AR-02', 'LB', 'ar', TRUE, 'Beirut', 'Request: interior', 'signal', 'explicit', 'عم دوّر على مهندس ديكور لشقة ببيروت', '["عم دوّر على مهندس ديكور لشقة ببيروت","بدي مهندس ديكور لشقتي ببيروت، مين بيشتغل تصميم داخلي وسعره كيف"]', TRUE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('AR-03', 'LB', 'ar', TRUE, NULL, 'Request: renovation', 'signal', 'explicit', 'مين بيعرف متعهد منيح لترميم بيت قديم؟', '["مين بيعرف متعهد منيح لترميم بيت قديم؟","شي متعهد شاطر بيرمم بيت قديم ببيروت"]', TRUE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('AR-04', 'LB', 'ar', TRUE, 'Metn', 'Request: construction', 'signal', 'explicit', 'بدنا شركة تنفيذ لعمار بناية بالمتن', '["بدنا شركة تنفيذ لعمار بناية بالمتن","شركة مقاولات بناء بالمتن سعر المتر تسليم مفتاح"]', TRUE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('AR-05', 'LB', 'ar', FALSE, NULL, 'Tender', 'tender', 'explicit', 'استدراج عروض لخدمات استشارية هندسية في لبنان', '["استدراج عروض لخدمات استشارية هندسية في لبنان","مناقصة استشارات هندسية لبنان طلب عروض أسعار"]', TRUE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('AR-06', 'LB', 'ar', FALSE, NULL, 'Early stage', 'signal', 'indirect', 'مشروع سكني جديد قيد التخطيط في لبنان', '["مشروع سكني جديد قيد التخطيط في لبنان","مشاريع سكنية جديدة عم تتخطط بلبنان"]', TRUE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('AR-07', 'LB', 'ar', FALSE, NULL, 'Hospitality: hotel', 'signal', 'indirect', 'افتتاح فندق جديد قريباً في لبنان', '["افتتاح فندق جديد قريباً في لبنان","فندق جديد بيفتح قريباً بلبنان"]', TRUE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('AR-08', 'LB', 'ar', FALSE, 'Beirut', 'Hospitality: restaurant', 'signal', 'indirect', 'تجهيز وتصميم مطعم جديد في بيروت', '["تجهيز وتصميم مطعم جديد في بيروت","ديكور مطعم جديد بيروت تجهيز وتصميم داخلي"]', TRUE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('AR-09', 'LB', 'ar', FALSE, NULL, 'Tender: reconstruction', 'tender', 'explicit', 'إعادة إعمار المنازل المتضررة في جنوب لبنان مناقصات', '["إعادة إعمار المنازل المتضررة في جنوب لبنان مناقصات","مناقصة إعمار البيوت المهدمة والمتضررة بالجنوب لبنان"]', TRUE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('AR-10', 'SA', 'ar', FALSE, NULL, 'Tender', 'tender', 'explicit', 'منافسة تصميم وإشراف هندسي منصة اعتماد', '["منافسة تصميم وإشراف هندسي منصة اعتماد","مناقصات اعتماد تصميم واشراف هندسي فرص حكومية السعودية"]', TRUE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('AR-11', 'SA', 'ar', FALSE, 'Riyadh', 'Developer', 'signal', 'indirect', 'مطور عقاري يعلن عن مشروع سكني جديد في الرياض', '["مطور عقاري يعلن عن مشروع سكني جديد في الرياض","شركة تطوير عقاري تطلق مشروع فلل وشقق جديد في الرياض 2025"]', TRUE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('AR-12', 'SA', 'ar', FALSE, 'Jeddah', 'Request', 'signal', 'explicit', 'أبحث عن مكتب هندسي لتصميم فيلا في جدة', '["أبحث عن مكتب هندسي لتصميم فيلا في جدة","مكاتب تصميم فلل في جدة معماري"]', TRUE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('AR-13', 'SA', 'ar', FALSE, NULL, 'Partner: subcontracting', 'signal', 'explicit', 'مقاول رئيسي يبحث عن مقاولي باطن تشطيبات السعودية', '["مقاول رئيسي يبحث عن مقاولي باطن تشطيبات السعودية","مطلوب مقاول باطن تشطيبات للمقاول الرئيسي في السعودية"]', TRUE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('AR-14', 'AE', 'ar', FALSE, 'Dubai', 'Early stage: hotel', 'signal', 'indirect', 'مشروع فندقي جديد في دبي مرحلة التصميم', '["مشروع فندقي جديد في دبي مرحلة التصميم","مشاريع فنادق جديدة في دبي قيد التصميم 2025"]', TRUE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('AR-15', 'AE', 'ar', FALSE, 'Abu Dhabi', 'Request: interior', 'signal', 'explicit', 'مطلوب شركة تصميم داخلي لفيلا في أبوظبي', '["مطلوب شركة تصميم داخلي لفيلا في أبوظبي","شركة ديكور داخلي فلل ابوظبي"]', TRUE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('AR-16', 'AE', 'ar', FALSE, 'Sharjah', 'Development', 'signal', 'indirect', 'إطلاق مشروع عقاري جديد في الشارقة', '["إطلاق مشروع عقاري جديد في الشارقة","مشاريع عقارية جديدة في الشارقة للبيع"]', TRUE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('AR-17', 'QA', 'ar', FALSE, NULL, 'Tender', 'tender', 'explicit', 'مناقصة أعمال تصميم مباني قطر أشغال', '["مناقصة أعمال تصميم مباني قطر أشغال","مناقصات تصميم وإنشاء مباني قطر دعوة لتقديم عروض استشارات هندسية معمارية الأشغال العامة"]', TRUE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('AR-18', 'QA', 'ar', FALSE, 'Doha', 'Development: commercial', 'signal', 'indirect', 'مشروع تجاري جديد في الدوحة قيد الإنشاء', '["مشروع تجاري جديد في الدوحة قيد الإنشاء","مشاريع تجارية جديدة بالدوحة تحت الإنشاء قطر"]', TRUE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('AR-19', 'OM', 'ar', FALSE, NULL, 'Tender', 'tender', 'explicit', 'طرح مناقصة تصميم وإشراف مبنى في سلطنة عمان', '["طرح مناقصة تصميم وإشراف مبنى في سلطنة عمان","عطاء استشارات هندسية تصميم وإشراف على تنفيذ مبنى منصة اعتماد عمان"]', TRUE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('AR-20', 'IQ', 'ar', FALSE, 'Erbil', 'Partner', 'signal', 'explicit', 'مشاريع سكنية جديدة في أربيل تبحث عن مقاولين', '["مشاريع سكنية جديدة في أربيل تبحث عن مقاولين","مطلوب مقاولين بناء لمشروع سكني جديد باربيل"]', TRUE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('FR-01', 'LB', 'fr', FALSE, NULL, 'Request', 'signal', 'explicit', 'Je cherche un architecte pour concevoir une maison au Liban', '["Je cherche un architecte pour concevoir une maison au Liban","architecte maison Liban prix construction villa Beyrouth"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('FR-02', 'LB', 'fr', FALSE, 'Beirut', 'Request: interior', 'signal', 'explicit', 'Recherche architecte d''intérieur pour appartement à Beyrouth', '["Recherche architecte d''intérieur pour appartement à Beyrouth","architecte d''intérieur Beyrouth appartement décoration prix"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('FR-03', 'LB', 'fr', FALSE, NULL, 'Tender', 'tender', 'explicit', 'Appel d''offres maîtrise d''œuvre Liban', '["Appel d''offres maîtrise d''œuvre Liban","appel d''offres architecte ingénieur Liban marché consultation bureau d''études"]', TRUE, TRUE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('FR-04', 'LB', 'fr', FALSE, NULL, 'Hospitality: hotel', 'signal', 'indirect', 'Ouverture prochaine d''un nouvel hôtel au Liban', '["Ouverture prochaine d''un nouvel hôtel au Liban","nouvel hôtel Liban ouverture bientôt 2025"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('FR-05', 'LB', 'fr', FALSE, NULL, 'Development', 'signal', 'indirect', 'Nouveau projet résidentiel en construction au Liban', '["Nouveau projet résidentiel en construction au Liban","projet immobilier neuf Liban appartements à vendre en construction"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('FR-06', 'LB', 'fr', FALSE, NULL, 'Request: renovation', 'signal', 'explicit', 'Recherche entreprise pour rénover une maison libanaise traditionnelle', '["Recherche entreprise pour rénover une maison libanaise traditionnelle","entrepreneur rénovation maison ancienne Liban devis travaux"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('FR-07', 'LB', 'fr', FALSE, 'Beirut', 'Hospitality: restaurant', 'signal', 'indirect', 'Aménagement d''un nouveau restaurant à Beyrouth', '["Aménagement d''un nouveau restaurant à Beyrouth","aménagement restaurant Beyrouth design intérieur cuisine équipement prix"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('FR-08', 'LB', 'fr', FALSE, NULL, 'Partner', 'signal', 'prospect', 'Entreprise de construction au Liban cherche bureau d''études partenaire', '["Entreprise de construction au Liban cherche bureau d''études partenaire","bureau d''étude construction Liban partenaire entreprise BTP Beyrouth"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('FR-09', 'CG', 'fr', FALSE, 'Brazzaville', 'Tender', 'tender', 'explicit', 'Appel d''offres études architecturales Brazzaville', '["Appel d''offres études architecturales Brazzaville","avis d''appel d''offres cabinet architecte Brazzaville marché de maîtrise d''œuvre"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('FR-10', 'CG', 'fr', FALSE, 'Pointe-Noire', 'Tender: construction', 'tender', 'explicit', 'Appel d''offres construction bâtiment Pointe-Noire', '["Appel d''offres construction bâtiment Pointe-Noire","avis d''appel d''offres travaux construction immeuble Pointe-Noire Congo"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('FR-11', 'CG', 'fr', FALSE, NULL, 'Tender: supervision', 'tender', 'explicit', 'Appel à manifestation d''intérêt bureau d''études contrôle et surveillance des travaux Congo', '["Appel à manifestation d''intérêt bureau d''études contrôle et surveillance des travaux Congo","avis AMI recrutement bureau de contrôle supervision travaux Brazzaville Pointe-Noire"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('FR-12', 'CG', 'fr', FALSE, 'Brazzaville', 'Hospitality: hotel', 'signal', 'indirect', 'Projet de construction d''hôtel à Brazzaville', '["Projet de construction d''hôtel à Brazzaville","construction hôtel Brazzaville appel d''offres marché travaux"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('FR-13', 'CG', 'fr', FALSE, 'Brazzaville', 'Request', 'signal', 'explicit', 'Recherche entreprise de construction pour villa à Brazzaville', '["Recherche entreprise de construction pour villa à Brazzaville","entreprise de construction maison villa Brazzaville prix devis maçon"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('FR-14', 'CG', 'fr', FALSE, 'Brazzaville', 'Partner: subcontracting', 'signal', 'explicit', 'Sous-traitance travaux de second œuvre Congo Brazzaville', '["Sous-traitance travaux de second œuvre Congo Brazzaville","entreprise de finition bâtiment Brazzaville appel d''offres sous-traitant"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('FR-15', 'CG', 'fr', FALSE, 'Pointe-Noire', 'Early stage', 'signal', 'indirect', 'Construction d''un nouveau siège social à Pointe-Noire', '["Construction d''un nouveau siège social à Pointe-Noire","construction siège social Pointe-Noire entreprise bâtiment bureaux Congo"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('FR-16', 'CG', 'fr', FALSE, 'Brazzaville', 'Developer', 'signal', 'indirect', 'Promoteur immobilier nouveau programme résidentiel Brazzaville', '["Promoteur immobilier nouveau programme résidentiel Brazzaville","immobilier Brazzaville appartement à vendre nouveau projet résidentiel promoteur"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('FR-17', 'CG', 'fr', FALSE, 'Pointe-Noire', 'Development: commercial', 'signal', 'indirect', 'Projet de centre commercial à Pointe-Noire', '["Projet de centre commercial à Pointe-Noire","nouveau centre commercial Pointe-Noire construction chantier galerie marchande"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('FR-18', 'CG', 'fr', FALSE, 'Brazzaville', 'Request: interior', 'signal', 'explicit', 'Architecte d''intérieur recherché pour bureaux à Brazzaville', '["Architecte d''intérieur recherché pour bureaux à Brazzaville","décorateur d''intérieur bureau Brazzaville prix devis"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('FR-19', 'CG', 'fr', FALSE, NULL, 'Tender: donor-funded', 'tender', 'explicit', 'AFD Congo appel d''offres réhabilitation de bâtiments', '["AFD Congo appel d''offres réhabilitation de bâtiments","AFD Congo avis d''appel d''offres travaux de réhabilitation bâtiment Brazzaville"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('FR-20', 'LB', 'fr', FALSE, NULL, 'Tender: donor-funded', 'tender', 'explicit', 'AFD Liban appel d''offres réhabilitation', '["AFD Liban appel d''offres réhabilitation","AFD Liban appels d''offres travaux réhabilitation ONG candidature"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('EN-01', 'GH', 'en', FALSE, 'Accra', 'Request', 'signal', 'explicit', 'Looking for an architect to design a house in Accra', '["Looking for an architect to design a house in Accra","best architect for house design Accra Ghana cost of building plans"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('EN-02', 'GH', 'en', FALSE, NULL, 'Tender', 'tender', 'explicit', 'Ghana tender architectural consultancy services', '["Ghana tender architectural consultancy services","Ghana architect consultancy tender invitation Ministry Ghana Gazette GETFund"]', TRUE, TRUE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('EN-03', 'GH', 'en', FALSE, 'Accra', 'Early stage: hotel', 'signal', 'indirect', 'New hotel project Accra planning approval', '["New hotel project Accra planning approval","new hotel building permit Accra Metropolitan Assembly approval"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('EN-04', 'GH', 'en', FALSE, 'Accra', 'Developer', 'signal', 'indirect', 'Real estate developer launches new residential project in Accra', '["Real estate developer launches new residential project in Accra","new housing estate launched Accra Ghana developer units for sale"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('EN-05', 'GH', 'en', FALSE, NULL, 'Partner', 'signal', 'explicit', 'International contractor seeks local design partner Ghana', '["International contractor seeks local design partner Ghana","foreign construction company looking for local architect partner in Ghana Accra Kumasi"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('EN-06', 'LR', 'en', FALSE, 'Monrovia', 'Tender: construction', 'tender', 'explicit', 'Liberia invitation for bids construction of building Monrovia', '["Liberia invitation for bids construction of building Monrovia","Liberia tender notice construction contract Monrovia bidding documents"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('EN-07', 'LR', 'en', FALSE, NULL, 'Tender: consultancy', 'tender', 'explicit', 'Request for expressions of interest consultancy design supervision Liberia', '["Request for expressions of interest consultancy design supervision Liberia","Liberia consultancy tender EOI design and supervision services bid notice"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('EN-08', 'LR', 'en', FALSE, 'Monrovia', 'Development', 'signal', 'indirect', 'New hotel or office building planned in Monrovia', '["New hotel or office building planned in Monrovia","upcoming hotel construction Monrovia Liberia new office building project 2025"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('EN-09', 'SL', 'en', FALSE, 'Freetown', 'Tender', 'tender', 'explicit', 'Sierra Leone tender design and supervision consultancy Freetown', '["Sierra Leone tender design and supervision consultancy Freetown","Sierra Leone consultancy tender design supervision works Freetown bid invitation"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('EN-10', 'SL', 'en', FALSE, 'Freetown', 'Request', 'signal', 'explicit', 'Looking for a contractor to build a house in Freetown', '["Looking for a contractor to build a house in Freetown","best builder for house construction in Freetown Sierra Leone cost per square meter"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('EN-11', 'SL', 'en', FALSE, 'Freetown', 'Development', 'signal', 'indirect', 'New residential estate development Freetown', '["New residential estate development Freetown","new housing estate for sale Freetown Sierra Leone land plots"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('EN-12', 'SA', 'en', FALSE, 'Riyadh', 'Developer', 'signal', 'explicit', 'Riyadh developer seeks design and build contractor for villas', '["Riyadh developer seeks design and build contractor for villas","Riyadh villa construction company turnkey contractor cost per sqm Saudi"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('EN-13', 'SA', 'en', FALSE, NULL, 'Early stage: hotel', 'signal', 'indirect', 'Saudi Arabia new boutique hotel project design stage', '["Saudi Arabia new boutique hotel project design stage","boutique hotel development Saudi Arabia design phase tender Riyadh AlUla Red Sea"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('EN-14', 'SA', 'en', FALSE, NULL, 'Partner: fit-out', 'signal', 'explicit', 'Saudi main contractor subcontract interior fit-out', '["Saudi main contractor subcontract interior fit-out","Saudi Arabia general contractor hiring subcontractor interior fit out company KSA"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('EN-15', 'AE', 'en', FALSE, 'Dubai', 'Tender: fit-out', 'tender', 'explicit', 'Dubai restaurant fit-out tender', '["Dubai restaurant fit-out tender","Dubai restaurant fit out contractor bids"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('EN-16', 'AE', 'en', FALSE, 'Dubai', 'Request: interior', 'signal', 'explicit', 'Need an interior designer for a villa in Dubai', '["Need an interior designer for a villa in Dubai","best interior designer villa Dubai cost per sq ft"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('EN-17', 'AE', 'en', FALSE, 'Abu Dhabi', 'Development', 'signal', 'indirect', 'Abu Dhabi new mixed-use development announced', '["Abu Dhabi new mixed-use development announced","new mixed-use project Abu Dhabi launched residential retail towers UAE"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('EN-18', 'QA', 'en', FALSE, NULL, 'Tender', 'tender', 'explicit', 'Qatar expression of interest architectural design services', '["Qatar expression of interest architectural design services","Qatar architect EOI consultancy tender Ashghal Mowasalat design services"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('EN-19', 'LB', 'en', FALSE, NULL, 'Tender: donor-funded', 'tender', 'explicit', 'Lebanon reconstruction tender engineering consultancy World Bank', '["Lebanon reconstruction tender engineering consultancy World Bank","Lebanon reconstruction tender engineering consultancy World Bank RFP"]', TRUE, TRUE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('EN-20', 'LB', 'en', FALSE, NULL, 'Request: renovation', 'signal', 'explicit', 'Looking for an architect in Lebanon to renovate an old house', '["Looking for an architect in Lebanon to renovate an old house","best architect renovation old house Lebanon Beirut Mount Lebanon cost"]', TRUE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('SP-AR-1', 'LB', 'ar', TRUE, NULL, 'Social: request', 'signal', 'explicit', 'مين بيعرف مهندس معماري منيح بلبنان؟', '["مين بيعرف مهندس معماري منيح بلبنان؟","مهندس معماري شاطر بلبنان توصية"]', FALSE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('SP-AR-2', 'LB', 'ar', TRUE, 'Beirut', 'Social: request: interior', 'signal', 'explicit', 'بدي مهندس ديكور يصمّملي بيتي ببيروت', '["بدي مهندس ديكور يصمّملي بيتي ببيروت","مهندس ديكور بيروت تصميم شقة داخلي"]', FALSE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('SP-AR-3', 'LB', 'ar', TRUE, NULL, 'Social: request', 'signal', 'explicit', 'baddi mohandes ma3mare ysammimli bet, 7ada bya3ref 7ada mni7?', '["baddi mohandes ma3mare ysammimli bet, 7ada bya3ref 7ada mni7?","mhandes me3mari mnee7 bil lebnen ye3mel tasmim le beit 3al 2aql, fi 7ada 3ando khebra?"]', FALSE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('SP-AR-4', 'SA', 'ar', FALSE, NULL, 'Social: request', 'signal', 'explicit', 'أبحث عن مكتب هندسي لتصميم فيلا', '["أبحث عن مكتب هندسي لتصميم فيلا","مكتب تصميم فلل في السعودية"]', FALSE, FALSE, TRUE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('SP-FR-1', 'CG', 'fr', FALSE, 'Brazzaville', 'Social: request', 'signal', 'explicit', 'Je cherche un architecte à Brazzaville', '["Je cherche un architecte à Brazzaville","architecte Brazzaville cabinet d''architecture contact"]', FALSE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('SP-FR-2', 'LB', 'fr', FALSE, 'Beirut', 'Social: request: interior', 'signal', 'explicit', 'Recherche architecte d''intérieur Beyrouth', '["Recherche architecte d''intérieur Beyrouth","architecte d''intérieur Beyrouth décoration appartement prix"]', FALSE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('SP-FR-3', 'LB', 'fr', FALSE, NULL, 'Social: request', 'signal', 'explicit', 'Besoin d''un architecte au Liban, des recommandations ?', '["Besoin d''un architecte au Liban, des recommandations ?","meilleur architecte Beyrouth avis recommandation"]', FALSE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('SP-FR-4', 'CG', 'fr', FALSE, NULL, 'Social: tender', 'tender', 'explicit', 'Appel d''offres maîtrise d''œuvre Congo', '["Appel d''offres maîtrise d''œuvre Congo","avis d''appel d''offres consultant maîtrise d''œuvre Brazzaville Pointe-Noire marché public"]', FALSE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('SP-EN-1', 'GH', 'en', FALSE, 'Accra', 'Social: request', 'signal', 'explicit', 'Looking for an architect in Accra, any recommendations?', '["Looking for an architect in Accra, any recommendations?","best architect firms Accra Ghana reviews contact"]', FALSE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('SP-EN-2', 'AE', 'en', FALSE, 'Dubai', 'Social: request: interior', 'signal', 'explicit', 'Need an interior designer for my villa in Dubai', '["Need an interior designer for my villa in Dubai","best interior designer villa Dubai renovation cost UAE"]', FALSE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('SP-EN-3', 'LB', 'en', FALSE, NULL, 'Social: request', 'signal', 'explicit', 'Can anyone recommend an architect in Lebanon?', '["Can anyone recommend an architect in Lebanon?","best architect firms Beirut Lebanon recommendations reviews"]', FALSE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
                    ('SP-EN-4', 'GH', 'en', FALSE, NULL, 'Social: request', 'signal', 'explicit', 'Seeking a design consultant for a new hotel project in Ghana', '["Seeking a design consultant for a new hotel project in Ghana","hotel interior designer Accra Ghana contractor for new hotel build"]', FALSE, FALSE, FALSE, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "lead_evidence");

            migrationBuilder.DropTable(
                name: "lead_hits");

            migrationBuilder.DropTable(
                name: "lead_search_settings");

            migrationBuilder.DropTable(
                name: "research_costs");

            migrationBuilder.DropTable(
                name: "research_sources");

            migrationBuilder.DropTable(
                name: "lead_objectives");

            migrationBuilder.DropTable(
                name: "lead_search_runs");

            migrationBuilder.DropTable(
                name: "leads");

            // grants and revokes made to people go before the permissions themselves
            migrationBuilder.Sql(
                "DELETE FROM `user_permission_overrides` WHERE `permission_code` IN ('lead_search:view', 'lead_search:run');");

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumns: new[] { "permission_code", "role_code" },
                keyValues: new object[] { "lead_search:run", "super_admin" });

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumns: new[] { "permission_code", "role_code" },
                keyValues: new object[] { "lead_search:view", "super_admin" });

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "code",
                keyValue: "lead_search:run");

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "code",
                keyValue: "lead_search:view");

            // someone still in the domain keeps the row (and this fails) on purpose
            migrationBuilder.DeleteData(
                table: "domains",
                keyColumn: "code",
                keyValue: "leads");
        }
    }
}
