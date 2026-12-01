using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ProibidoEntrada.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "proibido_entrada");

            migrationBuilder.CreateTable(
                name: "auditoria",
                schema: "proibido_entrada",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    tenant_cnpj = table.Column<string>(type: "text", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: true),
                    acao = table.Column<string>(type: "text", nullable: false),
                    entidade = table.Column<string>(type: "text", nullable: false),
                    entidade_id = table.Column<string>(type: "text", nullable: false),
                    dados = table.Column<string>(type: "text", nullable: false),
                    em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    hash_anterior = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_auditoria", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "empresas",
                schema: "proibido_entrada",
                columns: table => new
                {
                    cnpj = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    nome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_empresas", x => x.cnpj);
                });

            migrationBuilder.CreateTable(
                name: "projetos",
                schema: "proibido_entrada",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_cnpj = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    descricao = table.Column<string>(type: "text", nullable: true),
                    caminho_repositorio = table.Column<string>(type: "text", nullable: false),
                    modo_portao = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_projetos", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "usuarios",
                schema: "proibido_entrada",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_cnpj = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    nome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    senha_hash = table.Column<string>(type: "text", nullable: false),
                    papel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ativo = table.Column<bool>(type: "boolean", nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_usuarios", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "excecoes",
                schema: "proibido_entrada",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_cnpj = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    projeto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    impressao_digital = table.Column<string>(type: "text", nullable: false),
                    resumo = table.Column<string>(type: "text", nullable: false),
                    justificativa = table.Column<string>(type: "text", nullable: false),
                    responsavel = table.Column<string>(type: "text", nullable: false),
                    chamado = table.Column<string>(type: "text", nullable: false),
                    aprovada_por = table.Column<Guid>(type: "uuid", nullable: false),
                    aprovada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    valida_ate = table.Column<DateOnly>(type: "date", nullable: false),
                    revogada = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_excecoes", x => x.id);
                    table.ForeignKey(
                        name: "fk_excecoes_projetos_projeto_id",
                        column: x => x.projeto_id,
                        principalSchema: "proibido_entrada",
                        principalTable: "projetos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "historias",
                schema: "proibido_entrada",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_cnpj = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    projeto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "text", nullable: false),
                    titulo = table.Column<string>(type: "text", nullable: false),
                    descricao = table.Column<string>(type: "text", nullable: true),
                    criterios_aceite = table.Column<string>(type: "text", nullable: true),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_historias", x => x.id);
                    table.ForeignKey(
                        name: "fk_historias_projetos_projeto_id",
                        column: x => x.projeto_id,
                        principalSchema: "proibido_entrada",
                        principalTable: "projetos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "verificacoes",
                schema: "proibido_entrada",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_cnpj = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    projeto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    iniciada_por = table.Column<Guid>(type: "uuid", nullable: true),
                    iniciada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    concluida_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    modo_na_hora = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    portao = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    arquivos_lidos = table.Column<int>(type: "integer", nullable: false),
                    criticos = table.Column<int>(type: "integer", nullable: false),
                    altos = table.Column<int>(type: "integer", nullable: false),
                    medios = table.Column<int>(type: "integer", nullable: false),
                    baixos = table.Column<int>(type: "integer", nullable: false),
                    barraria_se_ativo = table.Column<int>(type: "integer", nullable: false),
                    cobertos_por_excecao = table.Column<int>(type: "integer", nullable: false),
                    hash_evidencia = table.Column<string>(type: "text", nullable: true),
                    erro = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_verificacoes", x => x.id);
                    table.ForeignKey(
                        name: "fk_verificacoes_projetos_projeto_id",
                        column: x => x.projeto_id,
                        principalSchema: "proibido_entrada",
                        principalTable: "projetos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "casos",
                schema: "proibido_entrada",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_cnpj = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    historia_id = table.Column<Guid>(type: "uuid", nullable: false),
                    titulo = table.Column<string>(type: "text", nullable: false),
                    passos = table.Column<string>(type: "text", nullable: true),
                    resultado_esperado = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    na_regressao = table.Column<bool>(type: "boolean", nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_casos", x => x.id);
                    table.ForeignKey(
                        name: "fk_casos_historias_historia_id",
                        column: x => x.historia_id,
                        principalSchema: "proibido_entrada",
                        principalTable: "historias",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "achados",
                schema: "proibido_entrada",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_cnpj = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    verificacao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    regra = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    severidade = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    arquivo = table.Column<string>(type: "text", nullable: false),
                    linha = table.Column<int>(type: "integer", nullable: true),
                    trecho = table.Column<string>(type: "text", nullable: false),
                    descricao = table.Column<string>(type: "text", nullable: false),
                    tem_correcao = table.Column<bool>(type: "boolean", nullable: false),
                    impressao_digital = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    coberto_por_excecao = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_achados", x => x.id);
                    table.ForeignKey(
                        name: "fk_achados_verificacoes_verificacao_id",
                        column: x => x.verificacao_id,
                        principalSchema: "proibido_entrada",
                        principalTable: "verificacoes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "defeitos",
                schema: "proibido_entrada",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_cnpj = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    historia_id = table.Column<Guid>(type: "uuid", nullable: false),
                    caso_id = table.Column<Guid>(type: "uuid", nullable: true),
                    da_exploracao = table.Column<bool>(type: "boolean", nullable: false),
                    titulo = table.Column<string>(type: "text", nullable: false),
                    descricao = table.Column<string>(type: "text", nullable: true),
                    severidade = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    publicado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    publicado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    corrigido_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    fechado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    fechado_por = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_defeitos", x => x.id);
                    table.ForeignKey(
                        name: "fk_defeitos_casos_caso_id",
                        column: x => x.caso_id,
                        principalSchema: "proibido_entrada",
                        principalTable: "casos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_defeitos_historias_historia_id",
                        column: x => x.historia_id,
                        principalSchema: "proibido_entrada",
                        principalTable: "historias",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "execucoes",
                schema: "proibido_entrada",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_cnpj = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    caso_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    resultado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    observacao = table.Column<string>(type: "text", nullable: true),
                    evidencia = table.Column<string>(type: "text", nullable: true),
                    executada_por = table.Column<Guid>(type: "uuid", nullable: false),
                    em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_execucoes", x => x.id);
                    table.ForeignKey(
                        name: "fk_execucoes_casos_caso_id",
                        column: x => x.caso_id,
                        principalSchema: "proibido_entrada",
                        principalTable: "casos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_achados_impressao_digital",
                schema: "proibido_entrada",
                table: "achados",
                column: "impressao_digital");

            migrationBuilder.CreateIndex(
                name: "ix_achados_verificacao_id",
                schema: "proibido_entrada",
                table: "achados",
                column: "verificacao_id");

            migrationBuilder.CreateIndex(
                name: "ix_auditoria_tenant_cnpj_id",
                schema: "proibido_entrada",
                table: "auditoria",
                columns: new[] { "tenant_cnpj", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_casos_historia_id",
                schema: "proibido_entrada",
                table: "casos",
                column: "historia_id");

            migrationBuilder.CreateIndex(
                name: "ix_defeitos_caso_id",
                schema: "proibido_entrada",
                table: "defeitos",
                column: "caso_id");

            migrationBuilder.CreateIndex(
                name: "ix_defeitos_historia_id",
                schema: "proibido_entrada",
                table: "defeitos",
                column: "historia_id");

            migrationBuilder.CreateIndex(
                name: "ix_defeitos_tenant_cnpj_status",
                schema: "proibido_entrada",
                table: "defeitos",
                columns: new[] { "tenant_cnpj", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_excecoes_projeto_id",
                schema: "proibido_entrada",
                table: "excecoes",
                column: "projeto_id");

            migrationBuilder.CreateIndex(
                name: "ix_excecoes_tenant_cnpj_projeto_id_impressao_digital",
                schema: "proibido_entrada",
                table: "excecoes",
                columns: new[] { "tenant_cnpj", "projeto_id", "impressao_digital" });

            migrationBuilder.CreateIndex(
                name: "ix_execucoes_caso_id",
                schema: "proibido_entrada",
                table: "execucoes",
                column: "caso_id");

            migrationBuilder.CreateIndex(
                name: "ix_historias_projeto_id",
                schema: "proibido_entrada",
                table: "historias",
                column: "projeto_id");

            migrationBuilder.CreateIndex(
                name: "ix_historias_tenant_cnpj_projeto_id_codigo",
                schema: "proibido_entrada",
                table: "historias",
                columns: new[] { "tenant_cnpj", "projeto_id", "codigo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_projetos_tenant_cnpj_nome",
                schema: "proibido_entrada",
                table: "projetos",
                columns: new[] { "tenant_cnpj", "nome" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_usuarios_tenant_cnpj_email",
                schema: "proibido_entrada",
                table: "usuarios",
                columns: new[] { "tenant_cnpj", "email" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_verificacoes_projeto_id",
                schema: "proibido_entrada",
                table: "verificacoes",
                column: "projeto_id");

            migrationBuilder.CreateIndex(
                name: "ix_verificacoes_tenant_cnpj_projeto_id_iniciada_em",
                schema: "proibido_entrada",
                table: "verificacoes",
                columns: new[] { "tenant_cnpj", "projeto_id", "iniciada_em" });

            // Auditoria só recebe linha nova: UPDATE e DELETE são recusados pelo próprio banco.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION proibido_entrada.auditoria_somente_insercao() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'auditoria é somente inserção';
                END $$;

                CREATE TRIGGER auditoria_sem_alteracao
                BEFORE UPDATE OR DELETE ON proibido_entrada.auditoria
                FOR EACH ROW EXECUTE FUNCTION proibido_entrada.auditoria_somente_insercao();

                CREATE TRIGGER auditoria_sem_truncate
                BEFORE TRUNCATE ON proibido_entrada.auditoria
                FOR EACH STATEMENT EXECUTE FUNCTION proibido_entrada.auditoria_somente_insercao();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS proibido_entrada.auditoria_somente_insercao() CASCADE;");

            migrationBuilder.DropTable(
                name: "achados",
                schema: "proibido_entrada");

            migrationBuilder.DropTable(
                name: "auditoria",
                schema: "proibido_entrada");

            migrationBuilder.DropTable(
                name: "defeitos",
                schema: "proibido_entrada");

            migrationBuilder.DropTable(
                name: "empresas",
                schema: "proibido_entrada");

            migrationBuilder.DropTable(
                name: "excecoes",
                schema: "proibido_entrada");

            migrationBuilder.DropTable(
                name: "execucoes",
                schema: "proibido_entrada");

            migrationBuilder.DropTable(
                name: "usuarios",
                schema: "proibido_entrada");

            migrationBuilder.DropTable(
                name: "verificacoes",
                schema: "proibido_entrada");

            migrationBuilder.DropTable(
                name: "casos",
                schema: "proibido_entrada");

            migrationBuilder.DropTable(
                name: "historias",
                schema: "proibido_entrada");

            migrationBuilder.DropTable(
                name: "projetos",
                schema: "proibido_entrada");
        }
    }
}
