# proibido-ENTRADA

Produto que o cliente instala na própria infraestrutura para **descobrir o que já existe, mostrar o risco com o
porquê e, nas próximas fases, refazer melhor**: esteira do zero, cofre de segredos, backup com prova de restauração e
vigia contra invasão e queda. O painel é só controle.

```
 servidor do cliente                                   painel (ZEST)
 ┌──────────────────────────────┐   https, de dentro   ┌──────────────────────────┐
 │ agente (só lê, sem root)     │ ───── para fora ───▶ │ API .NET 10 + Postgres   │
 │  ├ /etc, /proc  (ro)         │   nunca abre porta   │  diagnóstico (regras)    │
 │  ├ repositórios (ro)         │                      │  auditoria encadeada     │
 │  └ proxy do Docker (só GET)  │                      │ web Next.js              │
 └──────────────────────────────┘                      └──────────────────────────┘
```

## Software livre

> **Tudo vai estar disponível na comunidade DevHumilde, sem custo:** código, componentes, biblioteca nativa, wrappers
> para cada linguagem, modelos de esteira e documentação.

Licença **LGPL 2.1 ou posterior** ([LICENSE](LICENSE)), a mesma do Projeto ACBr: pode usar, inclusive dentro de sistema
fechado; quem melhorar um componente devolve a melhoria. Não há cobrança de licença, uso ou execução.

Suporte da comunidade por issues, sem prazo: estude a documentação e o código. Quem quer acompanhamento direto até
finalizar contrata **assessoria**, que é o único serviço cobrado.

## Componentes

Cada componente é usável sozinho, no costume ACBr. Configuração em `PE.ini` (`[Secao]` e `Chave=Valor`).

| Componente | O que faz | Situação |
|---|---|---|
| `ProibidoEntrada.Esteira` | Regra de entrada nos ambientes (dev → hml → main): promoção, hotfix, retorno, histórico divergente | pronto |
| `pe` (`ProibidoEntrada.Cli`) | Linha de comando dos componentes, binário nativo sem .NET instalado | pronto |
| `ProibidoEntrada.Varredura` | Verificação de código, Dockerfile, compose e pipeline | pronto (será dividido em Codigo, Docker, Pipeline) |
| `libpe` (`ProibidoEntrada.Lib`) | Biblioteca nativa (`.so`/`.dll`/`.dylib`) no costume ACBrLib, para qualquer linguagem | pronto |
| `wrappers/` | C, Python, Java, Node, Go, PHP, Delphi/Lazarus | ver tabela abaixo |

### pe

```bash
dotnet publish src/ProibidoEntrada.Cli -c Release -r linux-x64 -o saida   # gera saida/pe (nativo, ~2,5 MB)
pe esteira conferir                                   # dentro de um PR/MR: GitHub, GitLab e Azure detectados sozinhos
pe esteira conferir --origem hotfix/x --destino main  # local ou em outra CI
pe esteira conferir --origem dev --destino hml --formato json
```

Saída: `0` aprovado, `1` barrado (com os commits e o comando para corrigir), `2` erro. Formatos: `github` (anotação no
PR e resumo), `gitlab`, `azure` (`##vso`), `texto`, `json`. `PE.ini`:

```ini
[Esteira]
Ambientes=dev,hml,main   ; do mais baixo para o mais alto
Remoto=origin
```

### libpe (qualquer linguagem)

```bash
dotnet publish src/ProibidoEntrada.Lib -c Release -r linux-x64 -o saida   # libpe.so (~2 MB); win-x64 → libpe.dll; osx-arm64 → libpe.dylib
```

Cabeçalho em [`include/pe.h`](include/pe.h). Mesmo costume do ACBrLib:

| Função | O que faz |
|---|---|
| `PE_Inicializar(eArqConfig)` / `PE_Finalizar()` | Ciclo de vida; `eArqConfig` é o `PE.ini` (vazio = padrão) |
| `PE_Nome`, `PE_Versao`, `PE_UltimoRetorno` | Informações e a última resposta ou mensagem de erro, inteira |
| `PE_ConfigLerValor`, `PE_ConfigGravarValor`, `PE_ConfigGravar` | Ler, mudar e gravar o `PE.ini` |
| `PE_EsteiraConferir(eOrigem, eDestino, eSha, ePastaRepo, sResposta, esTamanho)` | Componente Esteira; resposta em JSON |

- Texto em UTF-8; convenção `cdecl` em todas as plataformas.
- `esTamanho` entra com o tamanho do buffer e sai com o tamanho da resposta. Se sair maior ou igual ao buffer, a
  resposta foi cortada: leia inteira com `PE_UltimoRetorno`.
- Retorno: `0` ok/aprovado, `1` barrado, negativo é erro (`-1` não inicializada, `-2` parâmetro, `-10` erro), com a
  mensagem em `PE_UltimoRetorno`.
- Uma instância por processo; chamadas de várias threads são serializadas.

| Linguagem | Arquivo | Como chama | Testado na CI |
|---|---|---|---|
| C / C++ | [`wrappers/c/exemplo.c`](wrappers/c/exemplo.c) | `#include "pe.h"`, `-lpe` | sim (Linux) |
| Python 3 | [`wrappers/python/proibido_entrada.py`](wrappers/python/proibido_entrada.py) | `ctypes`, só biblioteca padrão | sim (Linux, Windows, macOS) |
| Java 17+ | [`wrappers/java/`](wrappers/java/src/proibidoentrada/LibPE.java) | JNA 5.x | sim (Linux) |
| Node.js | [`wrappers/node/proibido-entrada.js`](wrappers/node/proibido-entrada.js) | `koffi` | sim (Linux) |
| Go | [`wrappers/go/pe.go`](wrappers/go/pe.go) | cgo | sim (Linux) |
| PHP 7.4+ | [`wrappers/php/LibPE.php`](wrappers/php/LibPE.php) | extensão FFI | sim (Linux) |
| Delphi / Lazarus | [`wrappers/pascal/ProibidoEntrada.pas`](wrappers/pascal/ProibidoEntrada.pas) | `external`, `cdecl` | não (sem compilador Pascal na CI) |

[`wrappers/repo-de-teste.sh`](wrappers/repo-de-teste.sh) monta o repositório de cenário que os testes usam.

## Download

Sempre a última versão (links fixos, servem para colocar em site):

| Sistema | Pacote |
|---|---|
| Linux x86-64 (glibc 2.34+: Ubuntu 22.04+, Debian 12+, RHEL 9+) | https://github.com/VelosoSolutionP/esteira-humilde/releases/latest/download/proibido-entrada-linux-x64.tar.gz |
| Windows 10+ x64 | https://github.com/VelosoSolutionP/esteira-humilde/releases/latest/download/proibido-entrada-win-x64.zip |
| macOS Apple Silicon | https://github.com/VelosoSolutionP/esteira-humilde/releases/latest/download/proibido-entrada-osx-arm64.tar.gz |
| Conferência (SHA-256) | https://github.com/VelosoSolutionP/esteira-humilde/releases/latest/download/SHA256SUMS.txt |

Cada pacote traz `bin/pe`, `lib/libpe`, `include/pe.h`, os wrappers, a licença e um `LEIA-ME.txt`. Todas as versões:
https://github.com/VelosoSolutionP/esteira-humilde/releases

**Como sai uma versão:** a versão fica em `Directory.Build.props`. Quando ela chega na `main` pelo fluxo normal, um
DevOps cria a tag (`git tag v0.2.0 origin/main && git push origin v0.2.0`). A CI compila os três sistemas, testa cada
linguagem, confere se a tag bate com a versão e está na `main`, e publica a release com os pacotes e o `SHA256SUMS.txt`.
O Linux é compilado no Ubuntu 24.04 e um check barra binário que exija CPU acima de x86-64-v2, para rodar em servidor antigo.

## Fases

| Fase | O quê | Estado |
|---|---|---|
| 1 | **Agente instalável, Descobrir e Diagnosticar** | pronto |
| 2 | Auditor (regras sem IA) e fluxo plano → aprovação → executa → desfaz | próximo |
| 3 | IA do ZEST gerando a esteira (GitLab e GitHub primeiro), entregue como PR/MR | |
| 4 | Cofre de segredos (sincroniza com variáveis do GitHub/GitLab/Azure) | |
| 5 | Backup criptografado com teste de restauração automático | |
| 6 | Vigia contra invasão e queda | |

A IA só propõe. Quem decide se pode executar é o Auditor (regras fixas) e, depois, uma pessoa no painel.

## O que o agente descobre (fase 1)

- **Servidor:** portas escutando para fora, SSH (root, senha, tentativas), firewall, atualização automática, disco,
  agendamento de backup.
- **Containers** (pelo proxy só de leitura): privilegiado, socket do Docker, pasta sensível do host, capacidades extras,
  rede/PID do host, root, porta publicada para fora (o Docker passa por fora do ufw), segredo em variável (só o nome),
  sem reinício, sem limite de memória, sem healthcheck, doente, reiniciando, imagem sem versão. Banco sem backup.
- **Repositórios** (pasta montada só leitura): segredo no código (mascarado), arquivo de credencial, dado pessoal em log,
  bibliotecas vulneráveis (OSV), Dockerfile (root, sem versão, ADD de URL, segredo na imagem), compose (privilegiado,
  socket, porta aberta), pipelines (curl | bash, ação sem SHA, pull_request_target, sem permissions), repositório sem esteira.
  Também a stack (.NET, Node, Next.js, Python, Docker…), que alimenta o gerador de esteira da fase 3.
- **Certificados TLS:** vencido, vencendo, cadeia inválida, TLS antigo.
- **GitHub, GitLab e Azure DevOps** (token só de leitura, fica no agente): repositório público, branch sem proteção, sem revisão, force push.

Cada risco vem do catálogo (`src/ProibidoEntrada.Application/Catalogo.cs`) com **por quê, como corrigir e referência**
(CIS, OWASP, OpenSSF). A nota (0 a 100) pesa cada tipo de problema uma vez, pela maior severidade.

## Segurança do próprio produto

| Escolha | Por quê |
|---|---|
| Agente chama o painel, nunca o contrário | Nenhuma porta nova no servidor do cliente. |
| Proxy do socket do Docker com `POST=0`, numa rede sem saída | Quem fala com o socket é root; o agente só lê containers. |
| Sem root, `cap_drop: ALL`, raiz somente leitura, `no-new-privileges` | Se o agente for comprometido, não tem o que escalar. |
| Convite de uso único (24 h), trocado por segredo de 256 bits guardado só como SHA-256 | Convite vazado depois de usado não serve; banco vazado não dá a credencial. |
| Credencial do agente e JWT das pessoas em esquemas separados | Um não abre a porta do outro. |
| Só fatos no inventário | Do código vai o trecho mascarado; das variáveis, só o nome; tokens Git ficam no agente. |
| Inventário com hash na auditoria encadeada | Dá para provar que o diagnóstico é daquele inventário. |

## Stack

.NET 10 (Minimal APIs, EF Core + migrations), Postgres do ZEST (schema e usuário `proibido_entrada`, multi-tenant por
CNPJ), Redis (sessão, bloqueio de login, travas, batida dos agentes), JWT + BCrypt, Next.js 16 + React 19, Docker.

Projetos: `Domain`, `Contratos` (o que o agente manda), `Varredura` (verificação sem IA, usada no painel e no agente),
`Application` (regras, catálogo, diagnóstico), `Infrastructure`, `Api`, `Agente`.

## Rodar o painel

```bash
docker compose up -d --build        # API 127.0.0.1:8130, web 127.0.0.1:3130
```

`.env` (não versionar): `PE_DB_SENHA`, `PE_JWT_CHAVE`, `PE_PASTA_REPOS`; opcional `PE_ENDERECO_PAINEL` (endereço que o agente usa).
Postgres já existente: [`docker-compose.zest.yml`](docker-compose.zest.yml).

## Instalar um agente

1. No painel: **Agentes e diagnóstico → Instalar um agente**. Copie o comando (o convite aparece uma vez só).
2. No servidor, com a pasta `instalador/` e a imagem `proibido-entrada-agente`:
   ```bash
   docker build -t proibido-entrada-agente:0.2.0 -f src/ProibidoEntrada.Agente/Dockerfile .   # até ter registry
   cd instalador && ./instalar.sh <painel> <convite>
   ```
3. Opcional no `instalador/.env`: `PE_PASTA_REPOS`, `PE_TLS`, `PE_GITHUB_TOKEN`, `PE_GITLAB_TOKEN`, `PE_AZURE_TOKEN` + `PE_AZURE_URL`.

O agente descobre na hora, depois a cada 6 horas ou quando alguém clica **Descobrir agora**.

## Testes

Antes de abrir PR, rode os testes .NET e, se mexeu na web, `npm run typecheck` dentro de `web/`.

`dotnet run --project tests/ProibidoEntrada.Tests`: 67 testes (IA por tarefa, segurança consolidada, entregas, voltas e DORA, esteira contra repositórios git de verdade, diagnóstico, catálogo, nota, Dockerfile/compose/pipeline,
leitura de /proc e do docker inspect sem vazar segredo, convite de uso único, credencial do agente, políticas de branch do Azure DevOps, novos/resolvidos,
auditoria, e as regras de QA e portão da primeira versão).

## Esteira CI

Ambientes: `dev` → `hml` → `main`. Só entra por PR com o check `esteira-ok` verde; ninguém faz force push nem apaga
ambiente. O merge é sempre de uma pessoa. Criar branch é livre: quem desenvolve parte de qualquer ambiente
(`feat/<dev>/<tarefa>` da `dev`, `hotfix/<dev>/<tarefa>` da `hml` ou da `main`).

**Quem libera cada ambiente** fica em [`.github/esteira.yml`](.github/esteira.yml): `todos` ou `devops`. Padrão:
`dev` e `hml` todos, `main` só DevOps (empresa que libera só `dev` troca `hml` para `devops`). Em ambiente `devops`, o
merge de qualquer outra pessoa é recusado pelo próprio GitHub (ruleset), mesmo clicando no botão. Depois de mudar o
arquivo, um admin roda `python3 .github/scripts/aplicar-esteira.py [dono/repositorio]`.

**Exceção:** dono, sócio e diretoria (time `excecao`; em conta pessoal, o dono) podem passar por cima do fluxo. Não é
bloqueado, é **auditado**: o workflow [`auditoria.yml`](.github/workflows/auditoria.yml) registra tudo o que entra em
`dev`, `hml` e `main` (quem, quando, PR, esteira, quem liberou) na branch `auditoria`, em `auditoria/AAAA.jsonl`, com
hash encadeado (mexer numa linha quebra a cadeia) e sem force push nem apagar. Entrada fora do fluxo (sem PR, esteira
vermelha, liberado por quem não é DevOps) abre issue `auditoria-excecao`. As regras valem como estavam antes do push:
não dá para se autorizar no mesmo commit. Limite honesto: admin do repositório consegue desligar os rulesets; para
resguardo fora do alcance dele, o registro vai também para a auditoria encadeada do painel (fase 2).

O job `conferir-promocao` (componente Esteira, pelo `pe`) olha os PRs para `hml` e `main` e, quando
barra, diz no PR o que é, quais commits e o comando para corrigir:

| PR | Regra |
|---|---|
| qualquer → `dev` | livre |
| `dev → hml`, `hml → main` | a origem tem tudo o que já está no destino (senão: **histórico divergente**, traga o destino antes) |
| `hotfix/*` → `hml`/`main` | criada a partir do destino e sem levar trabalho de ambiente de baixo ainda não promovido (senão: **pulando ambiente**) |
| `main → hml`, `hml → dev` | retorno de hotfix, livre |
| branch de tarefa → qualquer ambiente | nome `<tipo>/<dev>/<tarefa>` (ex.: `fix/fabiano.veloso/9999`); PR direto para `hml`/`main` só como `hotfix/...` |

### IA: custo e tempo por tarefa, jeito de pedir e o que fazer

A página **IA** do painel responde, sem trocar de ferramenta, se a IA que o time já usa está rendendo:

- **Custo e tempo por tarefa** (a tarefa vem do nome da branch, `tipo/dev/tarefa`), por dev e por modelo. O custo é o
  equivalente de API, calculado no painel pelos tokens e pela tabela de preços (`Ia:Precos`, conferir em
  https://claude.com/pricing). Cruza com as **Entregas**: tarefa que voltou e gastou muita IA aparece em destaque.
- **Jeito de pedir** (nota 0 a 100): pedido curto demais, pedido sem contexto (sem arquivo, erro ou critério),
  correção ("não era isso", "desfaz") e interrupção pesam contra. A nota é calculada **na máquina do dev**: o texto dos
  prompts e o código nunca saem de lá; vão só as contagens.
- **Governança**: o agente lista, em cada repositório do GitHub, o que orienta a IA (CLAUDE.md, AGENTS.md,
  `.github/copilot-instructions.md`, `.cursor/rules`, `.claude/skills`, `.claude/agents`, `.claude/commands`,
  `.claude/settings.json`, `.mcp.json`). Só o nome dos arquivos.
- **O que fazer**: recomendações com o porquê em números: criar arquivo de instruções, transformar tarefa repetida em
  skill, ganchos que rodam teste, treino de prompt, modo plano e subagentes, cache, modelo certo para cada tarefa,
  comparar com o plano contratado (`Ia:Cobranca` = `api` ou `assinatura`, `Ia:PlanoMensalUsdPorDev`) e, quando há muita
  coisa de prioridade alta ao mesmo tempo, assessoria.

Para medir, Dono, tech lead ou gestor gera uma **chave por dev** na própria página e o dev instala o
[`instalador/ia/pe-ia.py`](instalador/ia/pe-ia.py) (só Python, sem dependência):

```bash
mkdir -p ~/.config/pe-ia ~/.pe-ia && cp instalador/ia/pe-ia.py ~/.pe-ia/
printf 'PE_PAINEL=https://painel.suaempresa.com.br\nPE_IA_CHAVE=<chave>\n' > ~/.config/pe-ia/config && chmod 600 ~/.config/pe-ia/config
python3 ~/.pe-ia/pe-ia.py ver --transcript ~/.claude/projects/<projeto>/<sessao>.jsonl   # confere o que seria enviado
python3 ~/.pe-ia/pe-ia.py importar                                                     # sessões dos últimos 30 dias
```

Claude Code: gancho `SessionEnd` em `~/.claude/settings.json` chamando `python3 ~/.pe-ia/pe-ia.py claude-code`.
Copilot, Cursor e ChatGPT não deixam o histórico na máquina do mesmo jeito: registre ao fim da tarefa com
`pe-ia.py registrar --ferramenta copilot --minutos 40 [--custo 0.50]`.

### Segurança num lugar só

A página **Segurança** do painel junta o que hoje está espalhado: pior nota e riscos abertos de todos os servidores
(última descoberta de cada agente), **o que fazer primeiro** (os 15 riscos mais graves, com como corrigir e por que
importa, do catálogo), as quatro categorias (invasão, queda, vazamento, perda de dados), o código (segredos, arquivos
sensíveis, dado pessoal em log, dependências vulneráveis e repositórios sem verificação), as exceções aprovadas
(ativas, vencendo em 7 dias, vencidas), quem passou por cima da esteira nos últimos 90 dias e, para Dono e Auditor, a
integridade da cadeia de hash da auditoria do painel.

### Entregas: tempo de cada tarefa e quem precisa de ajuda

A tarefa e o dev vêm do nome da branch. A cada merge, a auditoria grava também: tarefa, dev, quando o PR abriu, o
primeiro commit, quantas vezes a esteira barrou o PR (commit com `esteira-ok` vermelha que precisou de outro commit) e
quais tarefas **chegaram** no ambiente com aquele merge (pelo grafo do git, vale para promoção e hotfix). Com isso o
painel mede cada tarefa: desenvolvimento (primeiro commit → PR), revisão e esteira (PR → `dev`), espera em `dev`
(→ `hml`), homologação (`hml` → `main`) e o total, por tarefa e por dev, mais as quatro métricas DORA (frequência de
deploy, lead time, taxa de falha = hotfixes ÷ deploys, tempo de restauração).

**Voltas** (configuráveis em `voltas.contar`): reabriu (outro PR da mesma tarefa depois de já ter entrado), esteira
barrou, hotfix em produção para a mesma tarefa, QA reprovou (caso de teste da história com o código da tarefa, contado
no painel). Ao atingir `voltas.avisar_em` (padrão 2), o tech lead e o gestor (`lideranca` no `esteira.yml`) são
avisados: issue `tarefa-precisa-ajuda` (uma por tarefa, com comentário a cada volta nova) e, se configurados nos
secrets, Teams/Slack (`PE_AVISO_WEBHOOK`) e e-mail (`PE_SMTP_*`, `PE_AVISO_EMAILS`). O painel avisa pelos mesmos
canais quando é a reprovação do QA que leva ao limite (`Avisos__Webhook`, `Avisos__Smtp__*`; e-mail vai para os
usuários com papel Tech lead e Gestor).

O agente traz o registro (`PE_GITHUB_TOKEN` com leitura de conteúdo) e o painel guarda cada linha uma vez. A página
**Entregas** é vista por Dono, Tech lead, Gestor e Auditor; quem precisa de ajuda não fica exposto para todo o time.

O workflow [`.github/workflows/ci.yml`](.github/workflows/ci.yml) executa os testes .NET, verifica tipos e build do
Next.js e constrói as imagens da API, do agente e da web; o job `esteira-ok` resume tudo. Push em `dev`, `hml` ou `main`
publica as três imagens no GitHub Container Registry (`ghcr.io/<dono>/<repo>-<servico>`): em `main` com a tag `<sha>`,
em `dev`/`hml` com `dev-<sha>`/`hml-<sha>`, e sempre a tag móvel do ambiente (`:dev`, `:hml`, `:main`). Usa só
`GITHUB_TOKEN`.

O deploy em DEV, HML e PROD ainda não está ativado: falta o desenho de onde cada ambiente roda. Quando houver, o
servidor de cada ambiente só precisa puxar a tag móvel correspondente.

## Da primeira versão (continua no código)

Verificação de repositório pelo painel com portão e exceção (tela **Repositórios e portão**) e o ciclo de QA
(histórias, triagem 3 de 3, Defeito, regressão: rotas `/api/v1/historias`, `/defeitos`, `/regressao`), fora do menu.
