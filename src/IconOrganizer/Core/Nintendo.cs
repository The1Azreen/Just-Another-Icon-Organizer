using System.Text.Json;
using System.Text.RegularExpressions;

namespace IconOrganizer.Core;

public sealed record NintendoGame(string Id, string Name);

/// <summary>The digital games of a Nintendo Account, as they were when the user last updated the list. Nothing about the account itself is kept here.</summary>
public sealed class NintendoLibrary
{
    /// <summary>The account's country, such as "US", so that games open in the right shop.</summary>
    public string Country { get; set; } = "";
    public DateTime Updated { get; set; }
    public List<NintendoGame> Games { get; set; } = [];
}

/// <summary>
/// Nintendo has no official way to read a library. This asks the page on which the user sees their own virtual game cards,
/// so it can stop working whenever Nintendo changes that page.
/// </summary>
public static partial class Nintendo
{
    public const string Host = "accounts.nintendo.com";
    public const string Page = $"https://{Host}/portal/vgcs/";

    /// <summary>Only Nintendo's own page may be asked, and only what it says is believed.</summary>
    public static bool IsPage(string? address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri is { Scheme: "https", Host: Host, IsDefaultPort: true } && uri.AbsolutePath.TrimEnd('/') == "/portal/vgcs";

    /// <summary>
    /// Runs inside the page. The page's data and the sign-in stay there; only the country and the games' names and ids are handed to this app.
    /// </summary>
    public const string Script = """
        (async () => {
          const say = message => window.chrome.webview.postMessage(message);
          try {
            const read = id => JSON.parse(document.getElementById(id)?.dataset.json ?? 'null');
            const data = read('data'), meta = read('meta'), state = read('state');
            const country = meta?.countries?.find(c => c.id === state?.user?.countryId)?.code, lang = state?.lang;
            if (!data?.idToken || !data.savannaClientId || !data.shopGraphQLApiUrl?.startsWith('https://') || !country || !lang) return say({ error: 'page' });
            const query = `query getVgcs($idToken: String!, $country: CountryCode!, $language: LanguageCode!, $shopId: Int!, $limit: Int!, $offset: Int!,
                $nasLanguage: String!, $order: RequestableVgcViewOrder!, $sortBy: RequestableVgcViewSortBy!)
              @inContext(country: $country, language: $language, shopId: $shopId) {
                account { vgc { list: vgcViewsV2(idToken: $idToken, limit: $limit, offset: $offset, language: $nasLanguage, order: $order, sortBy: $sortBy, isHidden: false) {
                  offsetInfo { total }
                  views { applicationId applicationName a: hasReleasedApplication b: hasReleasedNxApplication c: hasReleasedOunceApplication }
                } } } }`;
            const ask = async (offset, limit, nasLanguage) => {
              const answer = await fetch(data.shopGraphQLApiUrl, {
                method: 'POST', credentials: 'omit', signal: AbortSignal.timeout(30000),
                headers: { 'content-type': 'application/json', 'x-nintendo-savanna-client-id': data.savannaClientId },
                body: JSON.stringify({ query, variables: { idToken: data.idToken, country, language: lang.slice(0, 2), shopId: 3, limit, offset, nasLanguage, order: 'ASC', sortBy: 'ACTIVATED_DATE' } }),
              });
              if (!answer.ok) throw new Error('HTTP ' + answer.status);
              const json = await answer.json(), list = json.data?.account?.vgc?.list;
              if (json.errors?.length || !list?.views || !list.offsetInfo) throw new Error(String(json.errors?.[0]?.message ?? 'incomplete'));
              return list;
            };
            // The shop names some languages in another way than the page does.
            const special = { 'es-MX': 'es-419', 'zh-TW': 'zh-Hant', 'fr-CA': 'fr-CA', 'pt-BR': 'pt-BR', 'en-US': 'en-US', 'en-GB': 'en-GB' };
            const limit = 300, games = [];
            let language, list, problem;
            for (language of new Set([special[lang] ?? lang.slice(0, 2), 'en-GB', 'en-US'])) {
              try { list = await ask(0, limit, language); break; } catch (e) { problem ??= e; }
            }
            if (!list) throw problem;
            for (let offset = 0; ;) {
              for (const v of list.views) if (v.a || v.b || v.c) games.push({ id: v.applicationId, name: v.applicationName });
              offset += limit;
              if (offset >= list.offsetInfo.total || offset > 20000) break;
              list = await ask(offset, limit, language);
            }
            say({ country, games });
          } catch (e) { say({ error: 'shop', detail: String(e?.message ?? e).slice(0, 200) }); }
        })();
        """;

    /// <summary>Reads the script's answer. Throws <see cref="InvalidDataException"/> with something to tell the user when there is no list in it.</summary>
    public static NintendoLibrary Read(string json, DateTime now)
    {
        const string changed = "Nintendo's page doesn't give the list in the way this app knows. Nintendo may have changed it";
        Answer? answer;
        try { answer = JsonSerializer.Deserialize<Answer>(json, JsonSerializerOptions.Web); }
        catch (JsonException) { throw new InvalidDataException(changed); }
        if (answer?.Error == "shop") throw new InvalidDataException($"Nintendo didn't hand out the list ({answer.Detail})");
        if (answer?.Games is null || answer.Country is null || !CountryCode().IsMatch(answer.Country)) throw new InvalidDataException(changed);
        return new()
        {
            Country = answer.Country, Updated = now,
            Games = answer.Games.Where(g => g is not null && g.Id is not null && GameId().IsMatch(g.Id) && !string.IsNullOrWhiteSpace(g.Name))
                .Select(g => new NintendoGame(g.Id.ToLowerInvariant(), g.Name.Trim())).DistinctBy(g => g.Id).ToList(),
        };
    }

    sealed record Answer(string? Error, string? Detail, string? Country, List<NintendoGame>? Games);

    [GeneratedRegex(@"^[A-Z]{2}\z")] private static partial Regex CountryCode();
    [GeneratedRegex(@"^[0-9A-Fa-f]{16}\z")] private static partial Regex GameId();
}

public sealed partial class Controller
{
    /// <summary>Where the small browser keeps the sign-in to Nintendo, encrypted by Windows like in any browser.</summary>
    public string NintendoFolder => Path.Combine(Folder, "Nintendo");

    public void SetNintendo(NintendoLibrary library)
    {
        Data.Nintendo = library;
        Save();
        Changed?.Invoke();
    }

    /// <summary>Turns the link on, or off together with everything it has kept.</summary>
    public async Task UseNintendoAsync(bool on)
    {
        Data.UseNintendo = on;
        if (!on) Data.Nintendo = null;
        Save();
        Changed?.Invoke();
        if (!on && !await ForgetNintendoAsync()) Said?.Invoke("The Nintendo sign-in is still in use. It will be removed when this app starts again", true);
    }

    /// <summary>Removes the sign-in. The browser may hold on to its files for a moment after its window has closed.</summary>
    public async Task<bool> ForgetNintendoAsync(int tries = 20)
    {
        for (; tries > 0; tries--)
        {
            if (Data.UseNintendo || !Directory.Exists(NintendoFolder)) return true;
            try { await Task.Run(() => Directory.Delete(NintendoFolder, recursive: true)); return true; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { if (tries > 1) await Task.Delay(250); }
        }
        return false;
    }
}
