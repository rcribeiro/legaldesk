namespace LegalDesk.Platform.Configuration.Contracts;

/// <summary>
/// A User's own preferences (<c>/api/me/preferences</c>), read by other modules outside the User's request, e.g. the language of a
/// notification e-mail (<see cref="Locale"/>). Never for anything a User must not be able to set for themselves.
/// </summary>
public interface IUserPreferences
{
    /// <summary>The name of the preference that holds the User's language: <c>pt-BR</c>, <c>en</c> or <c>es</c>.</summary>
    const string Locale = "locale";

    Task<string?> GetAsync(string login, string name, CancellationToken cancellationToken);

    /// <summary>
    /// Several Users' values of a few preferences at once, for a background job (e.g. the Missing Time Reminders' times):
    /// <c>(login, name) → value</c>, only for preferences set.
    /// </summary>
    Task<IReadOnlyDictionary<(string Login, string Name), string>> GetManyAsync(
        IReadOnlyCollection<string> logins, IReadOnlyCollection<string> names, CancellationToken cancellationToken);
}
