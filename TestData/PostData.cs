namespace TestProject.TestData;

// Each method returns the request body for a specific API test scenario.
internal static class PostData
{
    public const string CreatedTitle = "Test Post from Playwright";
    public const string UpdatedTitle = "Updated Test Post";
    public const string PatchedTitle = "Patched Title Only";
    public const string SpecialCharactersTitle = "Test with & symbols <>\"";

    public static object ForCreate() => new
    {
        title = CreatedTitle,
        content = $"This is test content created via API automation [qa-{Guid.NewGuid():N}]",
        status = "publish",
        excerpt = "Test excerpt"
    };

    public static object ForUpdate() => new
    {
        title = UpdatedTitle,
        content = "This content has been updated via API",
        excerpt = "Updated excerpt"
    };

    public static object ForPatch() => new
    {
        title = PatchedTitle
    };

    public static object ForUnauthorizedCreate() => new
    {
        title = "Unauthorized Post",
        content = "This should fail",
        status = "publish"
    };

    public static object WithInvalidStatus() => new
    {
        title = "Invalid status",
        content = "x",
        status = "not_a_real_status"
    };

    public static object WithSpecialCharacters() => new
    {
        title = SpecialCharactersTitle,
        content = "Testing special characters",
        status = "draft"
    };

    public static object ForPerformanceCreate() => new
    {
        title = "Performance Test Post",
        content = "Testing POST request speed",
        status = "draft"
    };

    public static object ForPerformanceUpdate() => new
    {
        title = "Updated Title",
        content = "Updated content"
    };

    public static object DraftForUpdate() => new
    {
        title = "Post to Update",
        content = "Initial content",
        status = "draft"
    };

    public static object DraftForDelete() => new
    {
        title = "Post to Delete",
        content = "Will be deleted",
        status = "draft"
    };
}
