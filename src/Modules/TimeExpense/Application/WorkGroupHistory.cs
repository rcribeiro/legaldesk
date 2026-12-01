using System.Text.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// A Work Group history row as data the screen words in the User's language (docs/specs/work-groups.md, "History"):
/// <c>{"v":1,"items":[...]}</c>, each item one part that changed (<c>created</c>, <c>name</c>, <c>active</c>, <c>purposes</c>,
/// <c>overMembers</c>, <c>seeLeaders</c>, <c>overLeaders</c>, <c>members</c>) with enum names and Professionals' initials.
/// Rows written before this format, and the Pre-load's, hold plain text, which the screen shows as it is.
/// </summary>
internal static class WorkGroupHistory
{
    /// <summary>Membership changes listed at most; the rest are counted (the row has 2,000 characters).</summary>
    private const int MembersListed = 40;

    private static readonly JsonSerializerOptions Options = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static JsonObject Created(WorkGroup g) => new()
    {
        ["t"] = "created",
        ["name"] = g.Name,
        ["active"] = g.Active,
        ["purposes"] = Names(g.Purposes),
        ["overMembers"] = Names(g.LeadersOverMembers),
        ["seeLeaders"] = g.LeadersSeeLeaders,
        ["overLeaders"] = Names(g.LeadersOverLeaders),
    };

    public static JsonObject Name(string before, string after) => new() { ["t"] = "name", ["before"] = before, ["after"] = after };

    public static JsonObject Active(bool after) => new() { ["t"] = "active", ["after"] = after };

    public static JsonObject Purposes(IEnumerable<WorkGroupPurpose> added, IEnumerable<WorkGroupPurpose> removed) =>
        new() { ["t"] = "purposes", ["added"] = Names(added), ["removed"] = Names(removed) };

    public static JsonObject Rights(string part, IEnumerable<WorkGroupRight> before, IEnumerable<WorkGroupRight> after) =>
        new() { ["t"] = part, ["before"] = Names(before), ["after"] = Names(after) };

    public static JsonObject SeeLeaders(bool after) => new() { ["t"] = "seeLeaders", ["after"] = after };

    /// <summary>
    /// Membership changes, Professionals by initials (ADR-0043 §6): <c>k</c> is the kind (Added, Removed, RoleChanged, StartMoved,
    /// Ended); days are ISO dates, left out when they are today (as before); removals last. Beyond <paramref name="listed"/>
    /// changes the rest are counted in <c>more</c>.
    /// </summary>
    public static JsonObject Members(
        IReadOnlyList<MembershipChange> changes, IReadOnlyDictionary<Guid, string> initials, DateOnly today, IReadOnlySet<Guid> stays, int listed = MembersListed)
    {
        string Who(Guid id) => initials.GetValueOrDefault(id) ?? "?";
        static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        JsonObject One(MembershipChange c)
        {
            var o = new JsonObject { ["k"] = c.Kind.ToString(), ["who"] = Who(c.ProfessionalId) };
            switch (c.Kind)
            {
                case MembershipChangeKind.Added:
                    o["role"] = c.Role.ToString();
                    break;
                case MembershipChangeKind.RoleChanged:
                    o["before"] = c.FromRole?.ToString();
                    o["after"] = c.Role.ToString();
                    break;
                case MembershipChangeKind.StartMoved:
                    o["role"] = c.Role.ToString();
                    o["was"] = c.Was is { } was ? Iso(was) : null;
                    o["day"] = Iso(c.Day);
                    return o;
                case MembershipChangeKind.Ended:
                    o["role"] = c.Role.ToString();
                    o["day"] = Iso(c.Day);
                    return o;
                default: // Removed
                    if (stays.Contains(c.ProfessionalId))
                    {
                        o["role"] = c.Role.ToString();
                    }

                    if (c.Day != today)
                    {
                        o["day"] = Iso(c.Day);
                    }

                    return o;
            }

            if (c.Day != today)
            {
                o["from"] = Iso(c.Day);
            }

            if (c.LeftOn is { } left)
            {
                o["until"] = Iso(left);
            }

            return o;
        }

        var ordered = changes.OrderBy(c => c.Kind == MembershipChangeKind.Removed).ToList();
        var item = new JsonObject
        {
            ["t"] = "members",
            ["changes"] = new JsonArray([.. ordered.Take(listed).Select(c => (JsonNode)One(c))]),
        };
        if (ordered.Count > listed)
        {
            item["more"] = ordered.Count - listed;
        }

        return item;
    }

    /// <summary>
    /// The row's text, never longer than <see cref="WorkGroupChange.ChangeMaxLength"/> (so it is never cut mid-JSON): the
    /// members list is shortened first (40, 20, 10, 5 changes, the rest counted), then whole items are
    /// left out and counted in <c>more</c>.
    /// </summary>
    public static string? Serialize(Func<int, IReadOnlyList<JsonObject>> items)
    {
        foreach (var listed in new[] { MembersListed, 20, 10, 5, 0 })
        {
            var all = items(listed);
            if (all.Count == 0)
            {
                return null;
            }

            for (var keep = all.Count; keep >= (listed == 0 ? 0 : all.Count); keep--)
            {
                var root = new JsonObject { ["v"] = 1, ["items"] = new JsonArray([.. all.Take(keep).Select(i => i.DeepClone())]) };
                if (keep < all.Count)
                {
                    root["more"] = all.Count - keep;
                }

                var text = root.ToJsonString(Options);
                if (text.Length <= WorkGroupChange.ChangeMaxLength)
                {
                    return text;
                }
            }
        }

        return new JsonObject { ["v"] = 1, ["items"] = new JsonArray() }.ToJsonString(Options);
    }

    public static string? Serialize(IReadOnlyList<JsonObject> items) => Serialize(_ => items);

    private static JsonArray Names<T>(IEnumerable<T> values) where T : struct, Enum =>
        new([.. values.Order().Select(v => (JsonNode)JsonValue.Create(v.ToString())!)]);
}
