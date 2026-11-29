using System.Globalization;

namespace LegalDesk.Platform.Tenancy.Contracts.Lists;

/// <summary>How lists sorted in memory order text: as in Portuguese, ignoring case and accents.</summary>
public static class ListText
{
    public static readonly StringComparer Comparer =
        StringComparer.Create(CultureInfo.GetCultureInfo("pt-BR"), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);
}
