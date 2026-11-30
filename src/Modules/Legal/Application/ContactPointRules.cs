using LegalDesk.Modules.Legal.Domain;

namespace LegalDesk.Modules.Legal.Application;

/// <summary>
/// The rules for a Person's Contact Point lists (docs/specs/person-contacts-and-names.md): formats, duplicates within the Person
/// and exactly one main entry per kind among those not archived. Archived entries are kept as they were and not checked.
/// </summary>
internal static class ContactPointRules
{
    public const int LabelMax = 60;

    public static void Validate(PersonData data, Person? saved, Action<string, string, string> add)
    {
        if (data.Emails is { } emails)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < emails.Count; i++)
            {
                var e = emails[i];
                if (e.Archived)
                {
                    NotSaved($"emails[{i}]", e, saved?.Emails, add);
                    continue;
                }

                Label($"emails[{i}]", e.Label, add);
                var unchanged = saved?.Emails.Any(s => s.Id == e.Id && s.ArchivedAt is null && s.Address == e.Address?.Trim()) == true;
                if (string.IsNullOrWhiteSpace(e.Address))
                {
                    add($"emails[{i}].address", "required", "The e-mail address is required.");
                }
                else if (!unchanged && !PersonValidator.IsValidEmail(e.Address))
                {
                    add($"emails[{i}].address", "invalid-email", "This e-mail address is not valid.");
                }
                else if (!seen.Add(ContactText.EmailKey(e.Address)))
                {
                    add($"emails[{i}].address", "duplicate-email", "This Person already has this e-mail address.");
                }
            }

            OneMain(emails, "emails", "one-main-email", "Exactly one e-mail must be the main one.", add);
        }

        if (data.Phones is { } phones)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < phones.Count; i++)
            {
                var p = phones[i];
                if (p.Archived)
                {
                    NotSaved($"phones[{i}]", p, saved?.Phones, add);
                    continue;
                }

                Label($"phones[{i}]", p.Label, add);
                var unchanged = saved?.Phones.Any(s => s.Id == p.Id && s.ArchivedAt is null && s.Number == p.Number?.Trim()) == true;
                var digits = ContactText.Digits(p.Number ?? "");
                if (string.IsNullOrWhiteSpace(p.Number))
                {
                    add($"phones[{i}].number", "required", "The phone number is required.");
                }
                else if (!unchanged && p.Number.Trim().Length > 30)
                {
                    add($"phones[{i}].number", "too-long", "At most 30 characters.");
                }
                else if (!unchanged && digits.Length < 8)
                {
                    add($"phones[{i}].number", "invalid-phone", "A phone number has at least 8 digits.");
                }
                else if (digits.Length > 0 && !seen.Add(digits))
                {
                    add($"phones[{i}].number", "duplicate-phone", "This Person already has this phone number.");
                }
            }

            OneMain(phones, "phones", "one-main-phone", "Exactly one phone must be the main one.", add);
        }

        if (data.SocialProfiles is { } profiles)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < profiles.Count; i++)
            {
                var s = profiles[i];
                if (s.Archived)
                {
                    NotSaved($"socialProfiles[{i}]", s, saved?.SocialProfiles, add);
                    continue;
                }

                Label($"socialProfiles[{i}]", s.Label, add);
                if (string.IsNullOrWhiteSpace(s.Handle))
                {
                    add($"socialProfiles[{i}].handle", "required", "The profile's address or handle is required.");
                }
                else if (s.Handle.Trim().Length > 300)
                {
                    add($"socialProfiles[{i}].handle", "too-long", "At most 300 characters.");
                }
                else if (!ContactText.IsSafeHandle(s.Handle))
                {
                    add($"socialProfiles[{i}].handle", "invalid-social-profile", "Type a web address (http or https) or a handle such as @name.");
                }
                else if ((ContactText.NetworkOf(s.Handle) ?? s.Network) is not { } network)
                {
                    add($"socialProfiles[{i}].network", "required", "Choose the network.");
                }
                else if (!seen.Add($"{network}:{ContactText.HandleKey(s.Handle)}"))
                {
                    add($"socialProfiles[{i}].handle", "duplicate-social-profile", "This Person already has this profile.");
                }
            }

            OneMain(profiles, "socialProfiles", "one-main-social-profile", "Exactly one profile must be the main one.", add);
        }
    }

    /// <summary>Only a saved entry can be archived: a new one sent as archived would store values nobody checked.</summary>
    public static void NotSaved<T>(string path, IContactPointData input, IEnumerable<T>? saved, Action<string, string, string> add) where T : IContactPoint
    {
        var known = saved?.Any(s => (input.Id is { } id && s.Id == id) || (input.Id is null && input.LegacyId is { } legacy && s.LegacyId == legacy)) == true;
        if (!known)
        {
            add(path, "contact-point-not-saved", "Only a saved entry can be archived; remove this one instead.");
        }
    }

    private static void Label(string path, string? label, Action<string, string, string> add)
    {
        if (label?.Trim().Length > LabelMax)
        {
            add($"{path}.label", "too-long", $"At most {LabelMax} characters.");
        }
    }

    private static void OneMain<T>(IReadOnlyList<T> items, string path, string code, string message, Action<string, string, string> add)
        where T : IContactPointData
    {
        if (items.Any(i => !i.Archived) && items.Count(i => i.Main && !i.Archived) != 1)
        {
            add(path, code, message);
        }
    }
}
