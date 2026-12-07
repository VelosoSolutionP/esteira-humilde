using Microsoft.EntityFrameworkCore;
using ProibidoEntrada.Application;
using ProibidoEntrada.Domain;
using ProibidoEntrada.Infrastructure.Persistencia;
using Shouldly;
using Xunit;

namespace ProibidoEntrada.Tests;

public sealed class SegurancaTests
{
    [Fact]
    public async Task Junta_servidores_codigo_excecoes_e_esteira_e_ordena_o_que_fazer_primeiro()
    {
        var quem = new Quem("11222333000181", Papel.Dono);
        var relogio = new Relogio();
        var db = new AppDb(new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, quem, relogio);
        var agora = relogio.GetUtcNow();
        var hoje = DateOnly.FromDateTime(agora.UtcDateTime);

        var ag = new Domain.Agente { Nome = "srv-loja", Host = "loja" };
        var antiga = new Descoberta { AgenteId = ag.Id, RecebidaEm = agora.AddDays(-2), Nota = 20 };
        var atual = new Descoberta { AgenteId = ag.Id, RecebidaEm = agora.AddHours(-1), Nota = 55, Resolvidos = 3 };
        db.AddRange(ag, antiga, atual,
            // Da descoberta antiga: não conta mais.
            new Risco { DescobertaId = antiga.Id, Codigo = "HOST-SSH-ROOT", Categoria = Categoria.Invasao, Severidade = Severidade.Critica, Ativo = "ssh" },
            new Risco { DescobertaId = atual.Id, Codigo = "HOST-SSH-SENHA", Categoria = Categoria.Invasao, Severidade = Severidade.Alta, Ativo = "ssh" },
            new Risco { DescobertaId = atual.Id, Codigo = "HOST-SEM-FIREWALL", Categoria = Categoria.Invasao, Severidade = Severidade.Critica, Ativo = "host", Novo = true },
            new Risco { DescobertaId = atual.Id, Codigo = "HOST-SSH-TENTATIVAS", Categoria = Categoria.Invasao, Severidade = Severidade.Baixa, Ativo = "ssh" });

        var p = new Projeto { Nome = "loja", CaminhoRepositorio = "/r/loja", ModoPortao = ModoPortao.Barrar };
        var semVerificacao = new Projeto { Nome = "site", CaminhoRepositorio = "/r/site" };
        var v = new Verificacao { ProjetoId = p.Id, Status = StatusVerificacao.Concluida, IniciadaEm = agora };
        db.AddRange(p, semVerificacao, v,
            new Achado { VerificacaoId = v.Id, Regra = RegraSeguranca.Segredo, Severidade = Severidade.Critica, Arquivo = ".env" },
            new Achado { VerificacaoId = v.Id, Regra = RegraSeguranca.Segredo, Severidade = Severidade.Critica, Arquivo = "a.cs", CobertoPorExcecao = true },
            new Achado { VerificacaoId = v.Id, Regra = RegraSeguranca.Dependencia, Severidade = Severidade.Alta, Arquivo = "package.json" },
            new Excecao { ProjetoId = p.Id, Resumo = "Segredo em a.cs", Responsavel = "Ana", Chamado = "CH-1", ValidaAte = hoje.AddDays(3) },
            new Excecao { ProjetoId = p.Id, Resumo = "Velha", Responsavel = "Bia", Chamado = "CH-2", ValidaAte = hoje.AddDays(-1) },
            new EventoEntrega { Repositorio = "org/loja", Hash = "x1", Ambiente = "main", Quem = "diretor", Excecao = true, Quando = agora.AddDays(-5) });
        await db.SaveChangesAsync();

        var r = await new ServicoSeguranca(db, relogio).Resumo(default);

        r.PiorNota.ShouldBe(55);
        r.Riscos.ShouldBe(new ContagemSeveridade(1, 1, 0, 1));
        r.Novos.ShouldBe(1);
        r.Resolvidos.ShouldBe(3);
        r.Prioridades[0].Codigo.ShouldBe("HOST-SEM-FIREWALL");      // crítico primeiro
        r.Prioridades[0].ComoCorrigir.ShouldNotBeNullOrWhiteSpace();
        r.Prioridades[0].Onde.ShouldBe("srv-loja");
        r.Categorias.Single(c => c.Categoria == Categoria.Invasao).Riscos.Total.ShouldBe(3);
        r.Codigo.ShouldBe(new CodigoSeguranca(2, Segredos: 1, 0, 0, Dependencias: 1, 0, Barrando: 1, SoObservando: 1, SemVerificacao: 1));
        (r.Excecoes.Ativas, r.Excecoes.VencendoEm7Dias, r.Excecoes.Vencidas).ShouldBe((1, 1, 1));
        r.Esteira.ForaDoFluxo90Dias.ShouldBe(1);
        r.Esteira.Ultimos[0].Quem.ShouldBe("diretor");
    }
}
