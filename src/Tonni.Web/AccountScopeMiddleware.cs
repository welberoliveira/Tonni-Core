using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Web;

public sealed record ProductSession(Product Product, string? PublicOrigin, bool TwoFactorEnabled)
{
    public string ContextCookie => "tonni-" + Product.Slug + ".context";
    public CookieOptions ContextCookieOptions(HttpRequest request) => new()
    {
        HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = request.IsHttps, Path = Product.Prefix
    };
}

public sealed class AccountScopeMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext http, TonniDb db, ProductSession product, AccessService security, Access access, RentalModules modules)
    {
        var path = http.Request.Path;
        if (http.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null || path == "/saude")
        {
            if (path != "/saude") http.Response.Headers.CacheControl = "no-store";
            await next(http);
            return;
        }
        var api = path.StartsWithSegments("/api");
        var enhancedSupport = http.Request.Headers[Pages.SupportModel.EnhancedFormHeader] == "1" && HttpMethods.IsPost(http.Request.Method)
            && (path.StartsWithSegments("/chamados") || path.StartsWithSegments("/atendimento"));
        var session = LocalSession.From(http);
        if (session is null)
        {
            if (api || enhancedSupport) { await Results.Problem(statusCode: 401, title: "Autenticação necessária").ExecuteAsync(http); return; }
            http.Response.Redirect(product.Product.Prefix + "/login?voltar=" + Uri.EscapeDataString(http.Request.PathBase + path + http.Request.QueryString));
            return;
        }

        http.Response.Headers.CacheControl = "no-store";
        var requestToken = http.RequestAborted;
        var readsAfterLock = ExpansionProducts.Includes(product.Product.Slug)
            || path.StartsWithSegments("/integracoes") || path.StartsWithSegments("/api/v1/integracoes")
            || path.StartsWithSegments("/chamados") || path.StartsWithSegments("/api/v1/chamados")
            || product.Product.Slug is "seguranca" or "climatizacao" or "sst" or "dedetizacao" or "agua-e-gas" or "energia-solar" or "locacao" || product.Product.Slug == "extintores"
            && (path.StartsWithSegments("/caixa") || path.StartsWithSegments("/fechamentos")
                || http.Request.RouteValues["page"] is "/WorkshopStockForm" or "/WorkshopSupplierForm"
                || path.StartsWithSegments("/api/v1/caixa") || path.StartsWithSegments("/api/v1/fechamentos")
                || path.StartsWithSegments("/rota-coleta") || path.StartsWithSegments("/api/v1/rota-coleta")
                || path.StartsWithSegments(WorkshopCarriers.Path) || path.StartsWithSegments("/api/v1" + WorkshopCarriers.Path)
                || path.StartsWithSegments(WorkshopExpenses.Path) || path.StartsWithSegments("/api/v1" + WorkshopExpenses.Path)
                || path.StartsWithSegments("/balcao") || path.StartsWithSegments("/api/v1/balcao")
                || path.StartsWithSegments(WorkshopServiceCatalog.Path) || path.StartsWithSegments("/api/v1" + WorkshopServiceCatalog.Path)
                || path.StartsWithSegments("/fiscal") || path.StartsWithSegments("/api/v1/fiscal")
                || path.StartsWithSegments(WorkshopEmployees.Path) || path.StartsWithSegments("/api/v1" + WorkshopEmployees.Path)
                || path.StartsWithSegments(OrderAttachments.Path) || path.StartsWithSegments("/api/v1" + OrderAttachments.Path)
                || path.StartsWithSegments("/agenda") || path.StartsWithSegments("/api/v1/agenda")
                || path.StartsWithSegments("/equipe") || path.StartsWithSegments("/api/v1/equipe")
                || path.StartsWithSegments("/perfis") || path.StartsWithSegments("/api/v1/perfis")
                || path.StartsWithSegments("/permissoes")
                || path.StartsWithSegments("/compras") || path.StartsWithSegments("/api/v1/compras")
                || path.StartsWithSegments("/fornecedores") || path.StartsWithSegments("/api/v1/fornecedores")
                || path.StartsWithSegments(ReceivableReminders.Path) || path.StartsWithSegments("/api/v1" + ReceivableReminders.Path)
                || path.StartsWithSegments("/orcamentos") || path.StartsWithSegments("/api/v1/orcamentos")
                || path.StartsWithSegments("/inventario") || path.StartsWithSegments("/api/v1/inventario")
                || path.StartsWithSegments(WorkshopCertificateLinks.Path) || path.StartsWithSegments("/api/v1" + WorkshopCertificateLinks.Path)
                || path.StartsWithSegments("/clientes") || path.StartsWithSegments("/api/v1/clientes")
                || path.StartsWithSegments("/ordens") || path.StartsWithSegments("/api/v1/ordens") || path.StartsWithSegments("/operacao")
                || path.StartsWithSegments("/api/v1/campo")
                || path.StartsWithSegments(SolarPlanPortal.Path) || path.StartsWithSegments("/api/v1" + SolarPlanPortal.Path));
        // Operações que bloqueiam a filial leem o estado confirmado após adquirir o bloqueio.
        await using var transaction = readsAfterLock && !HttpMethods.IsGet(http.Request.Method) && !HttpMethods.IsHead(http.Request.Method)
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, requestToken)
            : await db.Database.BeginTransactionAsync(requestToken);
        var settled = false;
        async Task FinishAsync()
        {
            if (settled) return;
            if (http.Response.StatusCode < 400) await transaction.CommitAsync(requestToken);
            else await transaction.RollbackAsync(CancellationToken.None);
            settled = true;
        }
        try
        {
            Guid? company = null;
            Guid? branch = null;
            if (api && (http.Request.Headers.ContainsKey("X-Tonni-Empresa") || http.Request.Headers.ContainsKey("X-Tonni-Filial")))
            {
                if (!Guid.TryParse(http.Request.Headers["X-Tonni-Empresa"], out var explicitCompany)
                    || !Guid.TryParse(http.Request.Headers["X-Tonni-Filial"], out var explicitBranch))
                    throw new InvalidData("Informe os identificadores da empresa e da filial.");
                company = explicitCompany;
                branch = explicitBranch;
            }
            else if (http.Request.Cookies.TryGetValue(product.ContextCookie, out var raw))
            {
                var split = raw.Split(':');
                if (split.Length == 2 && Guid.TryParse(split[0], out var savedCompany) && Guid.TryParse(split[1], out var savedBranch))
                { company = savedCompany; branch = savedBranch; }
            }

            await security.ResolveLocalAsync(session.AccountId, !product.TwoFactorEnabled || session.RecentMfa, company, branch, requestToken);
            if (access.Current is { } selected && path!="/assinatura" && path!="/sair" && path!="/contexto"
                && path!="/api/v1/contexto" && !path.StartsWithSegments("/conta")
                && await ExpansionSubscriptions.ExpiredAsync(db,selected.CompanyId,DateTimeOffset.UtcNow,requestToken))
            {
                if (api || !ExpansionSubscriptions.CanRead(access)) throw new AccessDenied();
                http.Response.Redirect(product.Product.Prefix+"/assinatura");
                await FinishAsync();
                return;
            }
            if (product.Product.Slug == "energia-solar" && access.Current is { } unit
                && path != SolarCompanyLifecycle.RestorePath && path != "/api/v1" + SolarCompanyLifecycle.RestorePath)
            {
                var exclusive = HttpMethods.IsPost(http.Request.Method) && (path == SolarCompanyLifecycle.ClosePath
                    || path == "/api/v1" + SolarCompanyLifecycle.ClosePath || path == "/administracao"
                    || path.StartsWithSegments(SolarPlanPortal.Path) || path.StartsWithSegments("/api/v1" + SolarPlanPortal.Path))
                    || HttpMethods.IsPut(http.Request.Method) && path == "/api/v1/empresa";
                if (!await DbScope.LockOpenSolarCompanyAsync(db, unit.CompanyId, requestToken, exclusive)) throw new AccessDenied();
            }
            if (product.Product.Slug == "locacao" && access.Current is { } rentalUnit)
            {
                var exclusive = !HttpMethods.IsGet(http.Request.Method) && !HttpMethods.IsHead(http.Request.Method)
                    && (path == "/administracao" || path == "/api/v1/empresa"
                        || path.StartsWithSegments("/clientes") || path.StartsWithSegments("/api/v1/clientes")
                        || path.StartsWithSegments(DirectoryCsvImports.RentalPath)
                        || path.StartsWithSegments("/api/v1" + DirectoryCsvImports.RentalPath));
                if (!await DbScope.LockOpenRentalCompanyAsync(db, rentalUnit.CompanyId, requestToken, exclusive))
                    throw new AccessDenied();
            }
            if (product.Product.Slug == "extintores" && access.Current is { } workshopUnit && !AvailableWithoutWorkshopPlan(path)
                && !await http.RequestServices.GetRequiredService<SolarPlanPortal>().MayUseExtinguisherOperationsAsync(requestToken))
            {
                if (api)
                    await Results.Problem(statusCode: 403, title: "A vigência da assinatura de Extintores terminou.").ExecuteAsync(http);
                else if (!access.Support && SolarPlanPortal.CanRead(workshopUnit))
                    http.Response.Redirect(http.Request.PathBase + SolarPlanPortal.Path);
                else await Ui.ErrorPage(http.Request, 403, "A vigência da assinatura de Extintores terminou. Fale com a matriz da empresa.",
                    "/chamados", "Abrir Suporte Técnico").ExecuteAsync(http);
                await FinishAsync();
                return;
            }
            if (access.Current?.ThirdPartyId is not null && path != "/" && path != "/contexto"
                && !path.StartsWithSegments(SstThirdPartyAccess.Path) && !path.StartsWithSegments("/api/v1" + SstThirdPartyAccess.Path)
                && path != "/api/v1/contexto")
                throw new AccessDenied();
            var writing = !HttpMethods.IsGet(http.Request.Method) && !HttpMethods.IsHead(http.Request.Method);
            if (api && writing)
                await http.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(http);
            await modules.LoadForRequestAsync(path.Value, writing, requestToken);
            if (product.Product.Slug == "energia-solar")
                await http.RequestServices.GetRequiredService<SolarPlanModules>().LoadForRequestAsync(path.Value, requestToken);
            http.Response.OnStarting(FinishAsync);
            await next(http);
            await FinishAsync();
        }
        catch (Exception error) when (error is AccessDenied or RentalModuleDisabled or SolarModuleUnavailable or MissingRecord or InvalidData or ConcurrentEdit or DbUpdateConcurrencyException or AntiforgeryValidationException or ExternalUnavailable or HttpRequestException
                                     || error is MySqlException { Number: 1205 or 1213 }
                                     || error is DbUpdateException { InnerException: MySqlException { Number: 1062 or 1205 or 1213 } })
        {
            if (!settled) await transaction.RollbackAsync(CancellationToken.None);
            settled = true;
            if (http.Response.HasStarted) throw;
            var (status, title) = error switch
            {
                AccessDenied => (403, "Acesso restrito ao contexto autorizado."),
                RentalModuleDisabled or SolarModuleUnavailable => (403, error.Message),
                MissingRecord => (404, "Registro indisponível neste contexto."),
                InvalidData => (400, error.Message),
                ExternalUnavailable => (503, error.Message),
                HttpRequestException => (503, "O serviço externo está temporariamente indisponível."),
                AntiforgeryValidationException => (400, "Sessão do formulário expirada. Atualize a página."),
                DbUpdateConcurrencyException => (409, "O registro foi alterado. Atualize a página e tente novamente."),
                MySqlException => (409, "Houve uma alteração simultânea. Atualize a página e tente novamente."),
                DbUpdateException { InnerException: MySqlException { Number: 1205 or 1213 } } =>
                    (409, "Houve uma alteração simultânea. Atualize a página e tente novamente."),
                DbUpdateException => (409, "Já existe um registro com esta identificação."),
                _ => (409, error.Message)
            };
            if (api || enhancedSupport) await Results.Problem(statusCode: status, title: title).ExecuteAsync(http);
            else await Ui.ErrorPage(http.Request, status, title).ExecuteAsync(http);
        }
        catch
        {
            settled = true;
            throw;
        }
    }

    private static bool AvailableWithoutWorkshopPlan(PathString path) =>
        path == "/contexto" || path == "/api/v1/contexto" || path.StartsWithSegments("/conta")
        || path.StartsWithSegments("/api/v1" + WorkshopCompanyAccount.Path)
        || path.StartsWithSegments("/chamados") || path.StartsWithSegments("/api/v1/chamados")
        || path.StartsWithSegments(SolarPlanPortal.Path) || path.StartsWithSegments("/api/v1" + SolarPlanPortal.Path);
}
