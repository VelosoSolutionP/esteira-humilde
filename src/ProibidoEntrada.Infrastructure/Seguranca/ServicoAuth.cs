using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using ProibidoEntrada.Application;
using ProibidoEntrada.Domain;
using ProibidoEntrada.Infrastructure.Persistencia;
using StackExchange.Redis;

namespace ProibidoEntrada.Infrastructure.Seguranca;

public sealed class OpcoesJwt
{
    public string Emissor { get; set; } = "proibido-entrada";
    public string Publico { get; set; } = "proibido-entrada";
    /// <summary>Chave HMAC de no mínimo 32 bytes, vinda de variável de ambiente (nunca do código).</summary>
    public string ChaveAssinatura { get; set; } = "";
    public int MinutosAcesso { get; set; } = 15;
    public int DiasRefresh { get; set; } = 7;

    public SymmetricSecurityKey Chave()
    {
        var bytes = Encoding.UTF8.GetBytes(ChaveAssinatura);
        if (bytes.Length < 32)
            throw new InvalidOperationException("Jwt:ChaveAssinatura precisa de pelo menos 32 caracteres.");
        return new SymmetricSecurityKey(bytes);
    }
}

public static class Claims
{
    public const string Tenant = "tenant";
    public const string Papel = "papel";
    public const string Nome = "nome";
}

public sealed record Tokens(string AcessoToken, DateTimeOffset AcessoExpiraEm, string RefreshToken, UsuarioResumo Usuario);

public sealed record UsuarioResumo(Guid Id, string Nome, string Email, string Papel, string Cnpj, string Empresa);

public sealed class LoginInvalidoException() : Exception("E-mail, senha ou CNPJ não conferem.");

public sealed class MuitasTentativasException() : Exception("Muitas tentativas. Aguarde 15 minutos.");

/// <summary>Senha com BCrypt (custo 12), acesso por JWT curto e refresh token rotativo guardado no Redis.</summary>
public sealed class ServicoAuth(AppDb db, IConnectionMultiplexer redis, OpcoesJwt opcoes, TimeProvider relogio)
{
    public const int CustoBcrypt = 12;
    const int MaxFalhas = 5;
    static readonly TimeSpan JanelaFalhas = TimeSpan.FromMinutes(15);

    /// <summary>Hash fixo para gastar o mesmo tempo quando o usuário não existe (não entrega quem tem conta).</summary>
    static readonly string HashFalso = BCrypt.Net.BCrypt.HashPassword("proibido-entrada-falso", CustoBcrypt);

    public static string HashSenha(string senha) => BCrypt.Net.BCrypt.HashPassword(senha, CustoBcrypt);

    public static string SoDigitos(string s) => new(s.Where(char.IsAsciiDigit).ToArray());

    public static void ValidarSenhaNova(string senha)
    {
        if (senha.Length < 10)
            throw new RegraVioladaException("A senha precisa de pelo menos 10 caracteres.");
    }

    IDatabase R => redis.GetDatabase();

    public async Task<Tokens> Entrar(string cnpj, string email, string senha, CancellationToken ct)
    {
        cnpj = SoDigitos(cnpj);
        email = email.Trim().ToLowerInvariant();
        var chaveFalhas = $"pe:falhas:{cnpj}:{email}";
        var falhas = (int?)await R.StringGetAsync(chaveFalhas) ?? 0;
        if (falhas >= MaxFalhas)
            throw new MuitasTentativasException();

        var u = await db.Usuarios.IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.TenantCnpj == cnpj && x.Email == email && x.Ativo, ct);
        var ok = BCrypt.Net.BCrypt.Verify(senha, u?.SenhaHash ?? HashFalso);
        if (u is null || !ok)
        {
            var n = await R.StringIncrementAsync(chaveFalhas);
            if (n == 1)
                await R.KeyExpireAsync(chaveFalhas, JanelaFalhas);
            throw new LoginInvalidoException();
        }

        await R.KeyDeleteAsync(chaveFalhas);
        return await Emitir(u, ct);
    }

    public async Task<Tokens> Renovar(string refreshToken, CancellationToken ct)
    {
        // GETDEL: o refresh token vale uma vez só (rotação).
        var valor = await R.StringGetDeleteAsync(ChaveRefresh(refreshToken));
        if (valor.IsNullOrEmpty)
            throw new LoginInvalidoException();
        var partes = valor.ToString().Split('|');
        var id = Guid.Parse(partes[0]);
        var u = await db.Usuarios.IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.Id == id && x.TenantCnpj == partes[1] && x.Ativo, ct)
            ?? throw new LoginInvalidoException();
        return await Emitir(u, ct);
    }

    public Task Sair(string refreshToken) => R.KeyDeleteAsync(ChaveRefresh(refreshToken));

    async Task<Tokens> Emitir(Usuario u, CancellationToken ct)
    {
        var agora = relogio.GetUtcNow();
        var expira = agora.AddMinutes(opcoes.MinutosAcesso);
        var jwt = new JwtSecurityToken(
            opcoes.Emissor,
            opcoes.Publico,
            [
                new Claim(JwtRegisteredClaimNames.Sub, u.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                new Claim(Claims.Tenant, u.TenantCnpj),
                new Claim(Claims.Papel, u.Papel.ToString()),
                new Claim(Claims.Nome, u.Nome),
            ],
            notBefore: agora.UtcDateTime,
            expires: expira.UtcDateTime,
            signingCredentials: new SigningCredentials(opcoes.Chave(), SecurityAlgorithms.HmacSha256));
        var acesso = new JwtSecurityTokenHandler().WriteToken(jwt);

        var refresh = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        await R.StringSetAsync(ChaveRefresh(refresh), $"{u.Id}|{u.TenantCnpj}", TimeSpan.FromDays(opcoes.DiasRefresh));

        var empresa = await db.Empresas.Where(e => e.Cnpj == u.TenantCnpj).Select(e => e.Nome).FirstOrDefaultAsync(ct) ?? "";
        return new Tokens(acesso, expira, refresh,
            new UsuarioResumo(u.Id, u.Nome, u.Email, u.Papel.ToString(), u.TenantCnpj, empresa));
    }

    /// <summary>No Redis fica só o hash do refresh token.</summary>
    static string ChaveRefresh(string token) =>
        "pe:rt:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
