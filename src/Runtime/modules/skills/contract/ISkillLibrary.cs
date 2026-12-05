using TokyoWS.Runtime.Contract;

namespace TokyoWS.Runtime.Modules.Skills.Contract;

public sealed record Skill(string Id, string Instructions);

public static class EffectiveSkills
{
    public static IReadOnlyList<Skill> For(string roleKey, IReadOnlyList<Skill> custom)
    {
        var core = CoreSkills.For(roleKey);
        return
        [
            .. core.Select(skill => new Skill(skill.Id, skill.Instructions)),
            .. custom.Where(skill => !core.Any(item => string.Equals(item.Id, skill.Id, StringComparison.OrdinalIgnoreCase))),
        ];
    }
}

public interface ISkillLibrary
{
    IReadOnlyList<Skill> Load(IEnumerable<string> skillIds);

    IReadOnlyList<string> Missing(IEnumerable<string> skillIds);

    IReadOnlyList<Skill> Resolve(string roleKey, IReadOnlyList<SkillSnapshot>? snapshots, IEnumerable<string> skillIds);
}
