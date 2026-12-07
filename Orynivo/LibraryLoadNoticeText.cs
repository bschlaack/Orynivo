using System.Globalization;
using Orynivo.Localization;

namespace Orynivo;

/// <summary>Formats localized notices for unavailable library sources.</summary>
internal static class LibraryLoadNoticeText
{
    /// <summary>Returns localized failure text, or no notice for complete and cancelled loads.</summary>
    /// <param name="status">Aggregate load outcome.</param>
    /// <param name="unavailableNames">Display names of failed or timed-out sources.</param>
    /// <param name="strings">Current interface language.</param>
    /// <param name="isSearch">Whether the notice describes a search.</param>
    /// <returns>A localized notice, or an empty string when no notice is needed.</returns>
    internal static string Format(LibraryLoadStatus status, IEnumerable<string> unavailableNames,
        LocalizedStrings strings, bool isSearch = false)
    {
        var template = (status, isSearch) switch
        {
            (LibraryLoadStatus.Partial, false) => strings.LibraryLoadPartial,
            (LibraryLoadStatus.Failed, false) => strings.LibraryLoadFailed,
            (LibraryLoadStatus.Partial, true) => strings.SearchLoadPartial,
            (LibraryLoadStatus.Failed, true) => strings.SearchLoadFailed,
            _ => null
        };
        if (template is null)
            return string.Empty;

        var culture = CultureInfo.CurrentCulture;
        return string.Format(culture, template, string.Join(culture.TextInfo.ListSeparator + " ", unavailableNames));
    }
}
