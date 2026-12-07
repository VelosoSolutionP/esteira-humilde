using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using ProibidoEntrada.Api;
using ProibidoEntrada.Application;
using ProibidoEntrada.Infrastructure;
using ProibidoEntrada.Infrastructure.Persistencia;
using ProibidoEntrada.Infrastructure.Seguranca;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AdicionarInfra(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IUsuarioAtual, UsuarioAtualHttp>();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<TratadorDeErros>();

var jwt = builder.Configuration.GetSection("Jwt").Get<OpcoesJwt>() ?? new OpcoesJwt();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, EsquemaAgente>(EsquemaAgente.Nome, null)
    .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, EsquemaChaveIa>(EsquemaChaveIa.Nome, null)
    .AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidIssuer = jwt.Emissor,
        ValidAudience = jwt.Publico,
        IssuerSigningKey = jwt.Chave(),
        ValidateIssuerSigningKey = true,
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ClockSkew = TimeSpan.FromSeconds(30),
        NameClaimType = Claims.Nome,
        RoleClaimType = Claims.Papel,
    };
});
// Telas: só o JWT de uma pessoa. Rotas do agente: só a credencial do agente. Um não serve no lugar do outro.
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
        .RequireAuthenticatedUser()
        .RequireClaim(Claims.Tenant)
        .Build())
    .AddPolicy(EsquemaAgente.Politica, p => p
        .AddAuthenticationSchemes(EsquemaAgente.Nome)
        .RequireAuthenticatedUser()
        .RequireClaim(Claims.Tenant)
        .RequireClaim("tipo", "agente"))
    .AddPolicy(EsquemaChaveIa.Politica, p => p
        .AddAuthenticationSchemes(EsquemaChaveIa.Nome)
        .RequireAuthenticatedUser()
        .RequireClaim(Claims.Tenant)
        .RequireClaim("tipo", "chave-ia"));

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

// Comandos de linha: "migrar" aplica as migrations; "dono" cria a empresa e o primeiro dono.
if (args.Length > 0 && args[0] is "migrar" or "dono")
{
    Environment.ExitCode = await Comandos.Executar(app.Services, args);
    return;
}

if (app.Configuration.GetValue("Banco:MigrarNaSubida", true))
{
    using var escopo = app.Services.CreateScope();
    await escopo.ServiceProvider.GetRequiredService<AppDb>().Database.MigrateAsync();
}

app.UseExceptionHandler();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/saude", async (AppDb db, StackExchange.Redis.IConnectionMultiplexer redis) =>
{
    var banco = await db.Database.CanConnectAsync();
    var cache = redis.IsConnected;
    return banco && cache ? Results.Ok(new { ok = true }) : Results.Json(new { ok = false, banco, cache }, statusCode: 503);
}).AllowAnonymous();

var v1 = app.MapGroup("/api/v1");
v1.MapAuth();
v1.MapProjetos();
v1.MapQa();
v1.MapPainel();
v1.MapInfra();
app.MapAgente();

app.Run();

public partial class Program;
