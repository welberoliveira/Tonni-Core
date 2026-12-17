using Microsoft.AspNetCore.Mvc.Filters;
using Tonni.Application;

namespace Tonni.Web.Pages;

[AttributeUsage(AttributeTargets.Class)]
internal sealed class ValidateRecordFormContextAttribute : Attribute, IAsyncPageFilter
{
    public Task OnPageHandlerSelectionAsync(PageHandlerSelectedContext context) => Task.CompletedTask;

    public async Task OnPageHandlerExecutionAsync(PageHandlerExecutingContext context, PageHandlerExecutionDelegate next)
    {
        var request = context.HttpContext.Request;
        if (HttpMethods.IsPost(request.Method))
        {
            var form = request.HasFormContentType ? await request.ReadFormAsync(context.HttpContext.RequestAborted) : null;
            Guid.TryParse(form?["formCompany"].ToString(), out var company);
            Guid.TryParse(form?["formBranch"].ToString(), out var branch);
            var access = context.HttpContext.RequestServices.GetRequiredService<Access>();
            RecordForm.RequireFormContext(access, company, branch);
        }

        await next();
    }
}
