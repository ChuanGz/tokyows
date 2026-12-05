using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Host;
using TokyoWS.Runtime.Modules.Skills.Contract;

namespace TokyoWS.Runtime.Modules.Skills.Domain;

internal sealed class SkillLibrary(RuntimeOptions options) : ISkillLibrary
{
    public IReadOnlyList<Skill> Load(IEnumerable<string> skillIds) =>
        skillIds
            .Select(id => (Id: id, Path: PathFor(id)))
            .Where(skill => File.Exists(skill.Path))
            .Select(skill => new Skill(skill.Id, File.ReadAllText(skill.Path)))
            .ToList();

    public IReadOnlyList<string> Missing(IEnumerable<string> skillIds) =>
        skillIds.Where(id => !File.Exists(PathFor(id))).ToList();

    public IReadOnlyList<Skill> Resolve(string roleKey, IReadOnlyList<SkillSnapshot>? snapshots, IEnumerable<string> skillIds)
    {
        if (snapshots is null)
        {
            return EffectiveSkills.For(roleKey, Load(skillIds));
        }

        var byId = snapshots.ToDictionary(skill => skill.Id, StringComparer.Ordinal);
        return EffectiveSkills.For(roleKey, skillIds.Where(byId.ContainsKey).Select(id => new Skill(id, byId[id].Instructions)).ToList());
    }

    private string PathFor(string id)
    {
        if (id.Contains('/', StringComparison.Ordinal) || id.Contains('\\', StringComparison.Ordinal) || id.Contains("..", StringComparison.Ordinal))
        {
            return string.Empty;
        }

        return Path.Combine(options.SkillsDirectory, id + ".md");
    }
}
