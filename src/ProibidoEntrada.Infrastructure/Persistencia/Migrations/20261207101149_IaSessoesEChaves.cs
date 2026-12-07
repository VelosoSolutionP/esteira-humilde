using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProibidoEntrada.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class IaSessoesEChaves : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "chaves_ia",
                schema: "proibido_entrada",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_cnpj = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    dev = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    segredo_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    criada_por = table.Column<Guid>(type: "uuid", nullable: false),
                    criada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    usada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revogada = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chaves_ia", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "sessoes_ia",
                schema: "proibido_entrada",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_cnpj = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    chave_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ferramenta = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    sessao_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    dev = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    repositorio = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    branch = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    tarefa = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    modelo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modelos = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    inicio = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    fim = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    minutos_ativos = table.Column<double>(type: "double precision", nullable: false),
                    tokens_entrada = table.Column<long>(type: "bigint", nullable: false),
                    tokens_saida = table.Column<long>(type: "bigint", nullable: false),
                    tokens_cache_escrita = table.Column<long>(type: "bigint", nullable: false),
                    tokens_cache_leitura = table.Column<long>(type: "bigint", nullable: false),
                    custo_usd = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: false),
                    prompts = table.Column<int>(type: "integer", nullable: false),
                    prompts_curtos = table.Column<int>(type: "integer", nullable: false),
                    prompts_sem_contexto = table.Column<int>(type: "integer", nullable: false),
                    correcoes = table.Column<int>(type: "integer", nullable: false),
                    interrupcoes = table.Column<int>(type: "integer", nullable: false),
                    usos_de_ferramenta = table.Column<int>(type: "integer", nullable: false),
                    subagentes = table.Column<int>(type: "integer", nullable: false),
                    skills = table.Column<int>(type: "integer", nullable: false),
                    usou_plano = table.Column<bool>(type: "boolean", nullable: false),
                    compactacoes = table.Column<int>(type: "integer", nullable: false),
                    nota_prompt = table.Column<int>(type: "integer", nullable: false),
                    recebida_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sessoes_ia", x => x.id);
                    table.ForeignKey(
                        name: "fk_sessoes_ia_chaves_ia_chave_id",
                        column: x => x.chave_id,
                        principalSchema: "proibido_entrada",
                        principalTable: "chaves_ia",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_chaves_ia_tenant_cnpj_dev",
                schema: "proibido_entrada",
                table: "chaves_ia",
                columns: new[] { "tenant_cnpj", "dev" });

            migrationBuilder.CreateIndex(
                name: "ix_sessoes_ia_chave_id",
                schema: "proibido_entrada",
                table: "sessoes_ia",
                column: "chave_id");

            migrationBuilder.CreateIndex(
                name: "ix_sessoes_ia_tenant_cnpj_chave_id_ferramenta_sessao_id",
                schema: "proibido_entrada",
                table: "sessoes_ia",
                columns: new[] { "tenant_cnpj", "chave_id", "ferramenta", "sessao_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sessoes_ia_tenant_cnpj_fim",
                schema: "proibido_entrada",
                table: "sessoes_ia",
                columns: new[] { "tenant_cnpj", "fim" });

            migrationBuilder.CreateIndex(
                name: "ix_sessoes_ia_tenant_cnpj_repositorio_tarefa",
                schema: "proibido_entrada",
                table: "sessoes_ia",
                columns: new[] { "tenant_cnpj", "repositorio", "tarefa" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sessoes_ia",
                schema: "proibido_entrada");

            migrationBuilder.DropTable(
                name: "chaves_ia",
                schema: "proibido_entrada");
        }
    }
}
