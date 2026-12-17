using System.Text.Json.Serialization;

namespace Tonni.Modules;

public sealed class SstPcmsoProgram : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid? GroupId { get; set; }
    public Guid? RoleId { get; set; }
    public Guid DoctorId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Title { get; set; } = "";
    public string LegalRepresentative { get; set; } = "";
    public string RevisionNote { get; set; } = "";
    public string Remarks { get; set; } = "";
    public string Protocols { get; set; } = "[]";
    public string Model { get; set; } = "";
    public bool ShowWorkerCount { get; set; }
    public string? GroupColor { get; set; }
    public string? ExamColor { get; set; }
    public string? CoverName { get; set; }
    [JsonIgnore] public byte[]? CoverJpeg { get; set; }
    [JsonIgnore] public int? CoverWidth { get; set; }
    [JsonIgnore] public int? CoverHeight { get; set; }
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstPcmsoRevision : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ProgramId { get; set; }
    public Guid DoctorId { get; set; }
    public Guid OperationId { get; set; }
    public int Number { get; set; }
    public int SourceVersion { get; set; }
    public string Doctor { get; set; } = "";
    public string Scope { get; set; } = "";
    public string Title { get; set; } = "";
    public string RevisionNote { get; set; } = "";
    public string Protocols { get; set; } = "[]";
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public byte[] Content { get; set; } = [];
    public byte[]? WordContent { get; set; }
    public string? SourceFingerprint { get; set; }
}

public sealed class SstPcmsoNoticeSetting : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public bool Enabled { get; set; }
    public bool NotifyEmployer { get; set; }
    public string? ProtectedEmployerEmail { get; set; }
    public TimeOnly? Time { get; set; }
    public string Place { get; set; } = "";
    public int Version { get; set; } = 1;
}

public sealed class SstPcmsoEmployerNotice : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid JobId { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid ActorId { get; set; }
    public int SettingsVersion { get; set; }
    public string Exams { get; set; } = "[]";
    public DateOnly Day { get; set; }
    public TimeOnly Time { get; set; }
    public string Place { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset? Sent { get; set; }
}

public sealed class SstPcmsoExam : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid RevisionId { get; set; }
    public Guid ExamId { get; set; }
    public ushort Protocol { get; set; }
    public DateOnly ScheduledFor { get; set; }
}

public sealed class SstPcmsoCat : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid WorkerId { get; set; }
    public Guid RoleId { get; set; }
    public Guid? GroupId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Receipt { get; set; } = "";
    public string InitialReceipt { get; set; } = "";
    public DateOnly IssuedOn { get; set; }
    public string Communication { get; set; } = "";
    public string Occurrence { get; set; } = "";
    public string DiseaseCode { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstPcmsoFollowup : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid WorkerId { get; set; }
    public Guid RoleId { get; set; }
    public Guid? GroupId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public DateOnly From { get; set; }
    public DateOnly? Through { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstPcmsoDisease : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid WorkerId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public DateOnly ConfirmedOn { get; set; }
    public DateOnly? EndedOn { get; set; }
    public string Cid { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstPcmsoAnnualIssue : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ProgramId { get; set; }
    public Guid ProgramRevisionId { get; set; }
    public Guid ActorId { get; set; }
    public Guid OperationId { get; set; }
    public Guid? PreviousId { get; set; }
    public Guid? SupersedesId { get; set; }
    public ushort Number { get; set; }
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public DateTimeOffset Issued { get; set; }
    public string Author { get; set; } = "";
    public string Credential { get; set; } = "";
    public string Fingerprint { get; set; } = "";
    public string Snapshot { get; set; } = "";
    public byte[] Pdf { get; set; } = [];
    public byte[] Word { get; set; } = [];
}
