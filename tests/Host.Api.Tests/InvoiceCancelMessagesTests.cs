using System.Text.RegularExpressions;
using LegalDesk.Modules.Billing.Application.Invoices;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Every code <i>Reemitir</i> and the Invoice cancels answer with (docs/specs/invoices.md §3.7.5) is worded on the Invoice page in pt-BR,
/// en and es (<c>web/src/features/invoices/cancel-messages.ts</c>), and the page knows it. No database.
/// </summary>
public sealed class InvoiceCancelMessagesTests
{
    private const string Messages = "web/src/features/invoices/cancel-messages.ts";
    private const string Page = "web/src/features/invoices/invoice-page.tsx";

    [Fact]
    public async Task Every_refusal_code_has_a_message_in_three_languages_and_the_page_knows_it()
    {
        var ct = TestContext.Current.CancellationToken;
        var root = RepositoryRoot();
        var messages = await File.ReadAllTextAsync(Path.Combine(root, Messages), ct);
        var page = await File.ReadAllTextAsync(Path.Combine(root, Page), ct);
        foreach (var code in InvoiceCancelService.Codes)
        {
            // Once per language, never empty (Prettier may wrap the text onto the next line).
            var translations = Regex.Matches(messages, $"\"problem\\.{Regex.Escape(code)}\":\\s*\"(?<text>[^\"]*)\"");
            Assert.True(translations.Count == 3, $"problem.{code}: expected pt-BR, en and es in {Messages}, found {translations.Count}");
            Assert.All(translations, t => Assert.False(string.IsNullOrWhiteSpace(t.Groups["text"].Value), $"problem.{code} is empty"));
            Assert.Contains($"\"{code}\"", page, StringComparison.Ordinal);
        }
    }

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "LegalDesk.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("LegalDesk.sln not found above the test's directory.");
    }
}
