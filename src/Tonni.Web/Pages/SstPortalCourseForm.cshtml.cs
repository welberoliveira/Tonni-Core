using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstPortalCourseFormModel(SstPortal service) : SstPortalPage(service)
{
    public sealed class Fields
    {
        public Guid Catalog { get; set; }
        public string? Title { get; set; }
        public string? Instructor { get; set; }
        public int PassScore { get; set; } = 70;
        public bool RequiresPractice { get; set; }
        public List<LessonFields> Lessons { get; set; } = [new()];
        public List<QuestionFields> Questions { get; set; } = [new()];
        public int Version { get; set; }
        public Guid Operation { get; set; }
    }
    public sealed class LessonFields
    {
        public string? Title { get; set; }
        public string? Text { get; set; }
        public string? Video { get; set; }
    }
    public sealed class QuestionFields
    {
        public string? Prompt { get; set; }
        public string? A { get; set; }
        public string? B { get; set; }
        public string? C { get; set; }
        public int? Answer { get; set; }
    }
    [BindProperty] public Fields Input { get; set; } = new();
    public SstPortalDraft? Draft { get; private set; }
    public SstPortalOption[] Catalog { get; private set; } = [];
    public string FormAddress { get; private set; } = "";
    public string Title => Draft is null ? "Novo curso" : "Editar curso";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        Input.Operation = Guid.NewGuid();
        if (Draft is { Input: var data })
        {
            Input.Catalog = data.Catalog;
            Input.Title = data.Title;
            Input.Instructor = data.Instructor;
            Input.PassScore = data.PassScore;
            Input.RequiresPractice = data.RequiresPractice;
            Input.Version = data.Version;
            Input.Lessons = data.Material!.Lessons.Select(item => new LessonFields { Title = item.Title, Text = item.Text, Video = item.Video }).ToList();
            Input.Questions = data.Material.Questions.Select(item => new QuestionFields
                { Prompt = item.Prompt, A = item.Choices[0], B = item.Choices[1], C = item.Choices[2], Answer = item.Answer }).ToList();
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados do curso e da avaliação.");
            var material = new SstPortalMaterial(Input.Lessons.Select(item => new SstPortalLesson(item.Title ?? "", item.Text, item.Video)).ToArray(),
                Input.Questions.Select(item => new SstPortalQuestion(item.Prompt ?? "", [item.A ?? "", item.B ?? "", item.C ?? ""], item.Answer ?? -1)).ToArray());
            var saved = await Portal.SaveAsync(id, new(Input.Catalog, Input.Title, Input.Instructor, Input.PassScore, Input.RequiresPractice,
                material, Input.Version, Input.Operation), ct);
            return Done(saved, "Rascunho salvo.");
        }
        catch (InvalidData error) { await LoadAsync(id, ct); return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostPublicarAsync([FromRoute] Guid id, int versao, CancellationToken ct)
    {
        await Portal.PublishAsync(id, versao, ct);
        return Done(id, "Curso publicado.");
    }

    public async Task<IActionResult> OnPostArquivarAsync([FromRoute] Guid id, int versao, bool arquivar, CancellationToken ct)
    {
        await Portal.ArchiveAsync(id, versao, arquivar, ct);
        return Done(id, arquivar ? "Curso arquivado." : "Curso reativado.");
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Portal.Require();
        Draft = id.HasValue ? await Portal.DraftAsync(id.Value, ct) : null;
        Catalog = await Portal.CatalogAsync(Draft?.Course.Catalog, ct);
        FormAddress = id.HasValue ? BasePath + $"/{id:D}/editar" : BasePath + "/novo";
    }

    private IActionResult Done(Guid id, string message)
    {
        TempData["RegistroSalvo"] = message;
        return Redirect(BasePath + $"/{id:D}/editar");
    }
}
