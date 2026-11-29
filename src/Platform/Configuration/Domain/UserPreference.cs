namespace LegalDesk.Platform.Configuration.Domain;

/// <summary>
/// One of a User's own settings in this Tenant, kept on the server so it follows the User across browsers: which Guided
/// Tours they have seen, whether the navigation menu is collapsed, and similar choices about the screens. Never business
/// data, never shared between Users.
/// </summary>
public sealed class UserPreference
{
    private UserPreference()
    {
        UserName = Name = Value = "";
    }

    public UserPreference(string userName, string name, string value, DateTimeOffset updatedAt)
    {
        UserName = userName;
        Name = name;
        Value = value;
        UpdatedAt = updatedAt;
    }

    /// <summary>The signed-in User (the token's user name, as audit columns record it).</summary>
    public string UserName { get; private set; }

    /// <summary>e.g. <c>tour.clients.list</c> or <c>shell.sidebar</c>.</summary>
    public string Name { get; private set; }

    public string Value { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public void Change(string value, DateTimeOffset at)
    {
        Value = value;
        UpdatedAt = at;
    }
}
