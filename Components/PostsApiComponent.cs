using Microsoft.Playwright;
using System.Text.Json;

namespace TestProject.Components;

public sealed class PostsApiComponent(IAPIRequestContext request, System.Action<int>? onCreated = null, System.Action<int>? onDeleted = null)
{
    private const string Endpoint = "posts";

    private static async Task<IAPIResponse> SendAsync(Func<Task<IAPIResponse>> send)
    {
        try { return await send(); }
        catch (Exception exception) when (exception is PlaywrightException or TimeoutException)
        {
            // APIRequest errors may contain the complete Authorization header and body.
            // Keep the failure and its technical type, without the raw message/inner exception.
            throw new InvalidOperationException("WordPress request failed: " + exception.GetType().Name +
                ". Credentials and request data omitted; server-side completion may be unknown.");
        }
    }


    public async Task<IAPIResponse> CreateAsync(object data)
    {
        var response = await SendAsync(() => request.PostAsync(Endpoint, new() { DataObject = data }));
        if (response.Ok && onCreated is not null)
        {
            try
            {
                if (await response.JsonAsync() is JsonElement body && body.ValueKind == JsonValueKind.Object &&
                    body.TryGetProperty("id", out var value) && value.TryGetInt32(out var id) && id > 0) onCreated(id);
            }
            catch (Exception exception) when (exception is JsonException or PlaywrightException)
            {
                await response.DisposeAsync();
                throw;
            }
        }
        return response;
    }

    public Task<IAPIResponse> GetAllAsync() =>
        SendAsync(() => request.GetAsync(Endpoint));

    public Task<IAPIResponse> GetByIdAsync(int id) =>
        SendAsync(() => request.GetAsync($"{Endpoint}/{id}"));

    public Task<IAPIResponse> UpdateAsync(int id, object data) =>
        SendAsync(() => request.PutAsync($"{Endpoint}/{id}", new() { DataObject = data }));

    public Task<IAPIResponse> PatchAsync(int id, object data) =>
        SendAsync(() => request.PatchAsync($"{Endpoint}/{id}", new() { DataObject = data }));

    // force=true permanently deletes the post instead of moving it to trash.
    public async Task<IAPIResponse> DeleteAsync(int id)
    {
        var response = await SendAsync(() => request.DeleteAsync($"{Endpoint}/{id}?force=true"));
        if (response.Ok && onDeleted is not null)
        {
            try
            {
                if (await response.JsonAsync() is JsonElement body && body.ValueKind == JsonValueKind.Object &&
                    body.TryGetProperty("deleted", out var deleted) && deleted.ValueKind == JsonValueKind.True) onDeleted(id);
            }
            catch (Exception exception) when (exception is JsonException or PlaywrightException)
            {
                await response.DisposeAsync();
                throw;
            }
        }
        return response;
    }

    public Task<IAPIResponse> GetByStatusAsync(string status) =>
        SendAsync(() => request.GetAsync($"{Endpoint}?status={Uri.EscapeDataString(status)}"));

    public Task<IAPIResponse> GetWithPageSizeAsync(int perPage) =>
        SendAsync(() => request.GetAsync($"{Endpoint}?per_page={perPage}"));
}
