namespace TokyoWS.Engine.Modules.Doctor.Contract;

public enum CheckStatus
{
    Ok,
    Warning,
    Error,
}

public sealed record DoctorCheck(string Category, string Name, CheckStatus Status, string Message, string? Action);

public sealed record DoctorReport(bool Ready, IReadOnlyList<DoctorCheck> Checks, DateTimeOffset CheckedAt);

public interface IDoctor
{
    DoctorReport Run();
}
