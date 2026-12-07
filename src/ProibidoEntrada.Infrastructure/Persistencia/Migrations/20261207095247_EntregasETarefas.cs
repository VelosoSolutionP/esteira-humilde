using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProibidoEntrada.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class EntregasETarefas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "eventos_entrega",
                schema: "proibido_entrada",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_cnpj = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    repositorio = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ambiente = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    commit = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    quando = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    pr = table.Column<int>(type: "integer", nullable: true),
                    titulo = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    autor = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    quem = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    origem = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    tarefa = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    dev = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    pr_aberto_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    primeiro_commit_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    esteira_falhas = table.Column<int>(type: "integer", nullable: false),
                    excecao = table.Column<bool>(type: "boolean", nullable: false),
                    chegaram = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    recebido_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_eventos_entrega", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_eventos_entrega_tenant_cnpj_quando",
                schema: "proibido_entrada",
                table: "eventos_entrega",
                columns: new[] { "tenant_cnpj", "quando" });

            migrationBuilder.CreateIndex(
                name: "ix_eventos_entrega_tenant_cnpj_repositorio_hash",
                schema: "proibido_entrada",
                table: "eventos_entrega",
                columns: new[] { "tenant_cnpj", "repositorio", "hash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_eventos_entrega_tenant_cnpj_repositorio_tarefa",
                schema: "proibido_entrada",
                table: "eventos_entrega",
                columns: new[] { "tenant_cnpj", "repositorio", "tarefa" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "eventos_entrega",
                schema: "proibido_entrada");
        }
    }
}
