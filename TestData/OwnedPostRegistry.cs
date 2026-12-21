using Microsoft.Playwright;
using System.Text.Json;

namespace TestProject.TestData;

internal sealed class OwnedPostRegistry
{
    private readonly HashSet<int> ids = [];
    public void Track(int id)
    {
        if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id));
        ids.Add(id);
    }
    public void MarkDeleted(int id) => ids.Remove(id);

    // Retain failed IDs for diagnosis/a later explicit cleanup; never touch untracked IDs.
    public async Task<IReadOnlyList<int>> CleanupAsync(Func<int, Task<int>> delete)
    {
        var failed = new List<int>();
        foreach (var id in ids.ToArray())
        {
            try
            {
                var status = await delete(id);
                if (status is >= 200 and < 300 or 404) ids.Remove(id);
                else failed.Add(id);
            }
            catch (Exception exception) when (exception is PlaywrightException or HttpRequestException or TimeoutException or OperationCanceledException or JsonException or InvalidOperationException)
            {
                // Exception messages may contain HTTP credentials; expose only owned IDs.
                failed.Add(id);
            }
        }
        return failed;
    }
}
