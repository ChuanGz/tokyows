using TokyoWS.Runtime.Contract;

namespace TokyoWS.Runtime.Modules.Skills.Contract;

public sealed record Skill(string Id, string Instructions);

public static class EffectiveSkills
{
    public static IReadOnlyList<Skill> For(string roleKey, IReadOnlyList<Skill> custom)
    {
        var core = CoreSkills.For(roleKey);
        if (core is null)
        {
            return custom;
        }

        return [new Skill(core.Id, core.Instructions), .. custom.Where(skill => !string.Equals(skill.Id, core.Id, StringComparison.OrdinalIgnoreCase))];
    }
}

public interface ISkillLibrary
{
    IReadOnlyList<Skill> Load(IEnumerable<string> skillIds);

    IReadOnlyList<string> Missing(IEnumerable<string> skillIds);

    IReadOnlyList<Skill> Resolve(string roleKey, IReadOnlyList<SkillSnapshot>? snapshots, IEnumerable<string> skillIds);
}
