using System.Net.Http;
using System.Text.Json;
using ChromeClone.Core.Omnibox;

namespace ChromeClone.App.Services;

/// <summary>
/// Bing OpenSearch 联想（osjson）实现。返回结构是 JSON 数组：
/// [查询词, [联想词...], [描述...], [URL...]]，本类只取第二个元素的字符串数组。
/// 网络失败、超时、JSON 异常一律静默返回空列表（DoD 不依赖外网）。
/// </summary>
public sealed class BingSearchSuggestionService : ISearchSuggestionService
{
    private const string Endpoint = "https://api.bing.com/osjson.aspx?query=";

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromMilliseconds(1500),
    };

    public async Task<IReadOnlyList<string>> GetSuggestionsAsync(string query, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Array.Empty<string>();
        }

        var url = Endpoint + Uri.EscapeDataString(query);

        try
        {
            using var response = await Http.GetAsync(url, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);

            if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() < 2)
            {
                return Array.Empty<string>();
            }

            var suggestions = doc.RootElement[1];
            if (suggestions.ValueKind != JsonValueKind.Array)
            {
                return Array.Empty<string>();
            }

            var result = new List<string>(suggestions.GetArrayLength());
            foreach (var item in suggestions.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                {
                    var text = item.GetString();
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        result.Add(text);
                    }
                }
            }

            return result;
        }
        catch (OperationCanceledException)
        {
            return Array.Empty<string>(); // 超时/取消：静默降级
        }
        catch (HttpRequestException)
        {
            return Array.Empty<string>(); // 网络不可达：静默降级
        }
        catch (JsonException)
        {
            return Array.Empty<string>(); // 响应非预期：静默降级
        }
    }
}
