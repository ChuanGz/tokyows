using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Host;
using TokyoWS.Runtime.Modules.Skills.Contract;

namespace TokyoWS.Runtime.Modules.Skills.Domain;

internal sealed class SkillLibrary(RuntimeOptions options) : ISkillLibrary
{
    public IReadOnlyList<Skill> Load(IEnumerable<string> skillIds) =>
        skillIds
            .Where(options.Skills.ContainsKey)
            .Select(id => new Skill(id, options.Skills[id]))
            .ToList();

    public IReadOnlyList<string> Missing(IEnumerable<string> skillIds) =>
        skillIds.Where(id => !options.Skills.ContainsKey(id)).ToList();

    public IReadOnlyList<Skill> Resolve(string roleKey, IReadOnlyList<SkillSnapshot>? snapshots, IEnumerable<string> skillIds)
    {
        if (snapshots is null)
        {
            return EffectiveSkills.For(roleKey, Load(skillIds));
        }

        var byId = snapshots.ToDictionary(skill => skill.Id, StringComparer.Ordinal);
        return EffectiveSkills.For(roleKey, skillIds.Where(byId.ContainsKey).Select(id => new Skill(id, byId[id].Instructions)).ToList());
    }
}
