using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

// Execute somente na janela de migração, em uma origem separada do Tonni.
var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
string Need(string key) => builder.Configuration["Transition:" + key] ?? throw new InvalidOperationException("Configure Transition__" + key);
var product = Products.Find(Need("Product")) ?? throw new InvalidOperationException("Segmento inválido.");
var issuer = Need("Issuer").TrimEnd('/');
var destination = new Uri(Need("TonniOrigin"), UriKind.Absolute);
var privilegedAcr = Need("PrivilegedAcr");
var local = builder.Environment.IsDevelopment();
if ((!local && (destination.Scheme != "https" || new Uri(issuer).Scheme != "https")) ||
    !issuer.EndsWith("/realms/" + product.Slug, StringComparison.Ordinal) || privilegedAcr.Length == 0)
    throw new InvalidOperationException("Emissor, origem ou nível de autenticação incompatível.");
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    if (IPAddress.TryParse(builder.Configuration["Transition:ProxyAddress"], out var proxy)) options.KnownProxies.Add(proxy);
});
builder.Services.AddSingleton(product);
builder.Services.AddDbContext<TonniDb>(options => TonniDb.UseTonniMySql(options, Need("Database")));
builder.Services.AddDataProtection().SetApplicationName("tonni-transicao-" + product.Slug)
    .PersistKeysToFileSystem(Directory.CreateDirectory(Need("KeyDirectory")));
builder.Services.AddAntiforgery();
builder.Services.AddAuthorization();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.ExpireTimeSpan = TimeSpan.FromMinutes(5);
        options.SlidingExpiration = false;
        options.Cookie.Name = "tonni-transicao-" + product.Slug;
        options.Cookie.SecurePolicy = local ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    })
    .AddOpenIdConnect(options =>
    {
        options.Authority = issuer;
        options.ClientId = Need("ClientId");
        options.ClientSecret = Need("ClientSecret");
        options.RequireHttpsMetadata = !local;
        options.MapInboundClaims = false;
        options.ResponseType = "code";
        options.UsePkce = true;
        options.Scope.Add("email");
        options.Events.OnRedirectToIdentityProvider = context =>
        {
            context.ProtocolMessage.Prompt = "login";
            context.ProtocolMessage.SetParameter("ui_locales", "pt-BR");
            context.ProtocolMessage.SetParameter("acr_values", privilegedAcr);
            return Task.CompletedTask;
        };
    });
var app = builder.Build();
app.UseForwardedHeaders();
app.Use(async (http, next) =>
{
    http.Response.Headers.CacheControl = "no-store";
    http.Response.Headers["Referrer-Policy"] = "no-referrer";
    http.Response.Headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'; form-action 'self'";
    await next(http);
});
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/", (HttpContext http, IAntiforgery antiforgery) =>
{
    if (http.User.Identity?.IsAuthenticated != true)
        return Results.Challenge(new AuthenticationProperties { RedirectUri = "/" }, [OpenIdConnectDefaults.AuthenticationScheme]);
    var tokens = antiforgery.GetAndStoreTokens(http);
    return Results.Content($"""
        <!doctype html><html lang="pt-BR"><meta charset="utf-8"><title>Ativação · Tonni</title>
        <h1>Definir senha do Tonni</h1><form method="post" action="/definir">
        <input type="hidden" name="{WebUtility.HtmlEncode(tokens.FormFieldName)}" value="{WebUtility.HtmlEncode(tokens.RequestToken)}">
        <button>Continuar para definir senha</button></form>
        """, "text/html; charset=utf-8");
});
app.MapPost("/definir", async (HttpContext http, IAntiforgery antiforgery, TonniDb db, CancellationToken ct) =>
{
    if (!await antiforgery.IsRequestValidAsync(http)) return Results.BadRequest();
    var subject = http.User.FindFirstValue("sub");
    var email = http.User.FindFirstValue("email")?.Trim().ToLowerInvariant();
    if (subject is null || email is null || http.User.FindFirstValue("email_verified") != "true") return Results.Forbid();
    var account = await db.Accounts.IgnoreQueryFilters().SingleOrDefaultAsync(
        row => row.Issuer == issuer && row.Subject == subject && row.Active, ct);
    if (account is null) return Results.Forbid();
    var credential = await db.Credentials.SingleOrDefaultAsync(row => row.AccountId == account.Id && row.Email == email && row.EmailVerified, ct);
    if (credential is null) return Results.Forbid();
    var grants = await db.Memberships.IgnoreQueryFilters().Where(row => row.AccountId == account.Id && row.Active)
        .Select(row => new { row.Role, row.Permissions }).ToListAsync(ct);
    if ((credential.Support || grants.Any(row => row.Role == Roles.Administrator || row.Permissions.Contains(Permission.Clinical)))
        && http.User.FindFirstValue("acr") != privilegedAcr) return Results.Forbid();
    if (credential.PasswordHash is not null)
        return Results.Redirect(new Uri(destination, product.Prefix + "/login").AbsoluteUri);
    var raw = IdentitySecurity.Token();
    db.IdentityTokens.Add(new IdentityToken { Hash = IdentitySecurity.Hash(raw), AccountId = account.Id, Version = credential.Version,
        Purpose = "ativar", Expires = DateTimeOffset.UtcNow.AddMinutes(5) });
    db.IdentityAudits.Add(new IdentityAudit { AccountId = account.Id, Action = "migracao.ativar", Result = "permitida", Created = DateTimeOffset.UtcNow });
    await db.SaveChangesAsync(ct);
    await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect(new Uri(destination, product.Prefix + "/esqueci-a-senha?codigo=" + raw).AbsoluteUri);
}).RequireAuthorization();
await app.RunAsync();
