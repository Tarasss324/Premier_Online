using Microsoft.Playwright;

namespace TestProject.Components;

public sealed class PostsApiComponent(IAPIRequestContext request)
{
    private const string Endpoint = "posts";

    public Task<IAPIResponse> CreateAsync(object data) =>
        request.PostAsync(Endpoint, new() { DataObject = data });

    public Task<IAPIResponse> GetAllAsync() =>
        request.GetAsync(Endpoint);

    public Task<IAPIResponse> GetByIdAsync(int id) =>
        request.GetAsync($"{Endpoint}/{id}");

    public Task<IAPIResponse> UpdateAsync(int id, object data) =>
        request.PutAsync($"{Endpoint}/{id}", new() { DataObject = data });

    public Task<IAPIResponse> PatchAsync(int id, object data) =>
        request.PatchAsync($"{Endpoint}/{id}", new() { DataObject = data });

    // force=true permanently deletes the post instead of moving it to trash.
    public Task<IAPIResponse> DeleteAsync(int id) =>
        request.DeleteAsync($"{Endpoint}/{id}?force=true");

    public Task<IAPIResponse> GetByStatusAsync(string status) =>
        request.GetAsync($"{Endpoint}?status={Uri.EscapeDataString(status)}");

    public Task<IAPIResponse> GetWithPageSizeAsync(int perPage) =>
        request.GetAsync($"{Endpoint}?per_page={perPage}");
}
