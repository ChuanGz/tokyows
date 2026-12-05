namespace TokyoWS.Runtime.Modules.Providers.Contract;

public static class CliModel
{
    public const string Default = "default";

    public static bool UsesCliDefault(string model) =>
        string.IsNullOrWhiteSpace(model) || string.Equals(model, Default, StringComparison.OrdinalIgnoreCase);

    public static string[] Flag(string name, string model) => UsesCliDefault(model) ? [] : [name, model];
}
