using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProibidoEntrada.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AgentesEDiagnostico : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "agentes",
                schema: "proibido_entrada",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_cnpj = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    host = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    versao = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    segredo_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ultima_descoberta = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    descobrir_agora = table.Column<bool>(type: "boolean", nullable: false),
                    revogado = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_agentes", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "matriculas",
                schema: "proibido_entrada",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_cnpj = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    criada_por = table.Column<Guid>(type: "uuid", nullable: false),
                    criada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expira_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    usada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    agente_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_matriculas", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "descobertas",
                schema: "proibido_entrada",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_cnpj = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    agente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recebida_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    coletada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    inventario = table.Column<string>(type: "text", nullable: false),
                    hash_inventario = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    avisos = table.Column<string>(type: "text", nullable: false),
                    nota = table.Column<int>(type: "integer", nullable: false),
                    criticos = table.Column<int>(type: "integer", nullable: false),
                    altos = table.Column<int>(type: "integer", nullable: false),
                    medios = table.Column<int>(type: "integer", nullable: false),
                    baixos = table.Column<int>(type: "integer", nullable: false),
                    novos = table.Column<int>(type: "integer", nullable: false),
                    resolvidos = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_descobertas", x => x.id);
                    table.ForeignKey(
                        name: "fk_descobertas_agentes_agente_id",
                        column: x => x.agente_id,
                        principalSchema: "proibido_entrada",
                        principalTable: "agentes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "riscos",
                schema: "proibido_entrada",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_cnpj = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    descoberta_id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    categoria = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    severidade = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ativo = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    detalhe = table.Column<string>(type: "text", nullable: false),
                    arquivo = table.Column<string>(type: "text", nullable: true),
                    linha = table.Column<int>(type: "integer", nullable: true),
                    trecho = table.Column<string>(type: "text", nullable: true),
                    impressao_digital = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    novo = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_riscos", x => x.id);
                    table.ForeignKey(
                        name: "fk_riscos_descobertas_descoberta_id",
                        column: x => x.descoberta_id,
                        principalSchema: "proibido_entrada",
                        principalTable: "descobertas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_agentes_tenant_cnpj_nome",
                schema: "proibido_entrada",
                table: "agentes",
                columns: new[] { "tenant_cnpj", "nome" });

            migrationBuilder.CreateIndex(
                name: "ix_descobertas_agente_id",
                schema: "proibido_entrada",
                table: "descobertas",
                column: "agente_id");

            migrationBuilder.CreateIndex(
                name: "ix_descobertas_tenant_cnpj_agente_id_recebida_em",
                schema: "proibido_entrada",
                table: "descobertas",
                columns: new[] { "tenant_cnpj", "agente_id", "recebida_em" });

            migrationBuilder.CreateIndex(
                name: "ix_matriculas_token_hash",
                schema: "proibido_entrada",
                table: "matriculas",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_riscos_descoberta_id",
                schema: "proibido_entrada",
                table: "riscos",
                column: "descoberta_id");

            migrationBuilder.CreateIndex(
                name: "ix_riscos_tenant_cnpj_descoberta_id",
                schema: "proibido_entrada",
                table: "riscos",
                columns: new[] { "tenant_cnpj", "descoberta_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "matriculas",
                schema: "proibido_entrada");

            migrationBuilder.DropTable(
                name: "riscos",
                schema: "proibido_entrada");

            migrationBuilder.DropTable(
                name: "descobertas",
                schema: "proibido_entrada");

            migrationBuilder.DropTable(
                name: "agentes",
                schema: "proibido_entrada");
        }
    }
}
