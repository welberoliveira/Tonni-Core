using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityReportDeliveryRequiresApprovalAndKeepsTheIssuedRevisionAndRecipientScoped()
    {
        var product = Products.Find("seguranca")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var outsideUnit = admin.Units.First(item => item.BranchId != admin.BranchId && item.Can(Permission.Operations));
        var audit = new AccessService(db, admin);
        var keys = new EphemeralDataProtectionProvider();
        var reports = new SecurityReportDeliveries(db, admin, audit, product, keys);
        var work = new WorkService(db, admin, audit, product, securityReportDeliveries: reports);
        var documents = new StageDocuments(db, work, new(db, admin, audit, product), admin, audit, product);
        var company = new CompanyService(db, admin, audit);
        var contacts = new ClientDirectory(db, admin, audit);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var client = await company.AddClientAsync(new("Cliente de relatório " + tag, null, "Rua fictícia", "", "relatorio@example.invalid"), ct);
        var other = await company.AddClientAsync(new("Outro cliente " + tag, null, "Rua fictícia", "", ""), ct);
        var contact = await contacts.SaveContactAsync(null,
            new(client, "Contato autorizado", null, "contato@example.invalid", null, "E-mail"), ct);
        var unrelated = await contacts.SaveContactAsync(null,
            new(other, "Contato de outro cliente", null, "outro@example.invalid", null, "E-mail"), ct);

        var initial = await reports.SettingsAsync(ct);
        await reports.ChangeSettingsAsync(initial with { Automatic = true }, ct);
        var policy = await reports.SettingsAsync(ct);
        Assert.True(policy.Automatic);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => reports.ChangeSettingsAsync(initial with { Version = policy.Version - 1 }, ct));
        var approvals = new ApprovalPolicies(work, admin, product);
        var approvalRules = await approvals.ReadAsync(ct);
        await approvals.SaveAsync(null, new("Revisão do relatório " + tag, SecurityReportDeliveries.Kind, ApprovalPolicies.BranchAdministrator,
            ApprovalPolicies.Always, null, null, null, approvalRules.Version), ct);
        var due = SecurityScheduling.LocalDate(DateTimeOffset.UtcNow).AddDays(2);
        var order = await work.CreateAsync(new("Relatório fictício " + tag, client, technician.User.Id, due), ct);
        await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var fieldAudit = new AccessService(db, technician);
        var fieldReports = new SecurityReportDeliveries(db, technician, fieldAudit, product, keys);
        var field = new WorkService(db, technician, fieldAudit, product, securityReportDeliveries: fieldReports);
        await Assert.ThrowsAsync<AccessDenied>(() => fieldReports.SettingsAsync(ct));

        WorkResult? submitted = null;
        foreach (var stage in product.Stages)
        {
            var current = await field.GetAsync(order, false, ct);
            Assert.Equal(stage.Key, current.Next?.Key);
            var action = new WorkAction(Guid.NewGuid(), current.Order.Version, stage.Key, Values(product.Slug, current.Next!));
            submitted = await field.AdvanceAsync(order, action, false, ct);
        }
        Assert.NotNull(submitted);
        Assert.True(submitted.AwaitingApproval);
        Assert.False(submitted.Completed);
        Assert.False(await db.IssuedStageDocuments.AnyAsync(row => row.OrderId == order, ct));
        Assert.False(await db.SecurityReportDeliveries.AnyAsync(row => row.OrderId == order, ct));

        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var approval = Assert.Single((await work.GetAsync(order, false, ct)).Approvals!, row => row.Pending);
        var decision = new ApprovalDecision(submitted.Version, true, "Revisado para entrega");
        Assert.True((await work.DecideApprovalAsync(order, approval.Id, decision, ct)).Completed);
        Assert.True((await work.DecideApprovalAsync(order, approval.Id, decision, ct)).Repeated);
        var issued = Assert.Single((await documents.ReadAsync(order, SecurityReportDeliveries.Kind, ct)).Issued);
        var originalPdf = await documents.DownloadAsync(order, issued.Id, ct);
        Assert.Contains("%PDF", System.Text.Encoding.ASCII.GetString(originalPdf.Content[..4]));

        var panel = await reports.PanelAsync(order, issued.Id, 1, ct);
        Assert.Equal(new[] { Guid.Empty, contact }, panel.Contacts.Select(row => row.Id));
        var automatic = Assert.Single(panel.History);
        Assert.True(automatic.Automatic);
        Assert.Equal(("r•••@example.invalid", "Na fila"), (automatic.Recipient, automatic.Status));
        var queued = Assert.Single(await db.SecurityReportDeliveries.AsNoTracking().Where(row => row.DocumentId == issued.Id).ToArrayAsync(ct));
        Assert.Equal(policy.Version, queued.SettingsVersion);
        Assert.Equal(issued.Id, queued.DocumentId);
        Assert.DoesNotContain("relatorio@example.invalid", queued.ProtectedRecipient);
        var autoJob = await db.Jobs.SingleAsync(item => item.Id == queued.JobId, ct);
        Assert.DoesNotContain("@example.invalid", autoJob.Payload);

        await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var inPerson = new SecurityReportDeliveryInput(Guid.NewGuid(), SecurityReportDeliveries.InPerson, null, 0, "Recebedor fictício");
        var preview = await fieldReports.PreviewAsync(order, issued.Id, inPerson, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => fieldReports.ConfirmAsync(order, issued.Id, inPerson, ct));
        var accepted = inPerson with { Confirmation = preview.Confirmation };
        var delivery = await fieldReports.ConfirmAsync(order, issued.Id, accepted, ct);
        Assert.Equal(delivery, await fieldReports.ConfirmAsync(order, issued.Id, accepted, ct));
        Assert.Equal("Registrada", Assert.Single((await fieldReports.PanelAsync(order, issued.Id, 1, ct)).History, row => row.Id == delivery).Status);
        var email = new SecurityReportDeliveryInput(Guid.NewGuid(), SecurityReportDeliveries.Email, contact, 1, null);
        await Assert.ThrowsAsync<AccessDenied>(() => fieldReports.PreviewAsync(order, issued.Id, email, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => fieldReports.RevokeAsync(order, issued.Id, automatic.Id, ct));

        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        await Assert.ThrowsAsync<InvalidData>(() => reports.PreviewAsync(order, issued.Id, email with { Recipient = unrelated }, ct));
        var secondary = await reports.PreviewAsync(order, issued.Id, email, ct);
        var manual = await reports.ConfirmAsync(order, issued.Id, email with { Confirmation = secondary.Confirmation }, ct);
        var manualJob = await db.Jobs.SingleAsync(item => item.Id == manual, ct);
        string? token = null;
        await Assert.ThrowsAsync<IOException>(() => reports.DeliverAsync(manualJob, "https://teste.example.invalid", false, (message, _) =>
        {
            Assert.Equal("contato@example.invalid", message.Recipient);
            const string link = "https://teste.example.invalid/seguranca/receber-relatorio#acesso=";
            Assert.Contains(link, message.Body);
            token = message.Body[(message.Body.IndexOf(link, StringComparison.Ordinal) + link.Length)..];
            Assert.Matches("^[0-9a-f]{64}$", token);
            throw new IOException("Falha simulada do SMTP.");
        }, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => reports.DownloadAsync(token, ct));
        await contacts.SaveContactAsync(contact, new(client, "Contato autorizado", null, "alterado@example.invalid", null, "E-mail", 1), ct);
        Assert.Null(await reports.DeliverAsync(manualJob, "https://teste.example.invalid", false, UnexpectedSend, ct));
        await reports.ChangeSettingsAsync(policy with { Automatic = false }, ct);
        Assert.Null(await reports.DeliverAsync(autoJob, "https://teste.example.invalid", false, UnexpectedSend, ct));

        var outside = await SignIn(db, "admin", outsideUnit.CompanyId, outsideUnit.BranchId);
        var outsideReports = new SecurityReportDeliveries(db, outside, new(db, outside), product, keys);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideReports.PanelAsync(order, issued.Id, 1, ct));
        await transaction.RollbackAsync(ct);

        static Task UnexpectedSend(SecurityReportEmail _, CancellationToken __) => throw new InvalidOperationException("Envio indevido.");
    }
}
