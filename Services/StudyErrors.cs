namespace SnapBlast.Services;
public static class StudyErrors
{
    public static string Friendly(Exception ex) => ex switch
    {
        OperationCanceledException => "The request was cancelled or timed out. Try again.",
        HttpRequestException => "Cannot reach SnapBlast. Check your connection and try again.",
        PermissionException => "Camera or storage permission was denied. Check device settings.",
        FeatureNotSupportedException => "This feature is unavailable on your device. Try importing a file instead.",
        UnauthorizedAccessException => "Permission denied. Check your device settings.",
        System.Text.Json.JsonException => "The file or AI response could not be read. Try again or use another provider.",
        IOException => "Could not read or save the file. Check your storage and try again.",
        InvalidOperationException => ex.Message,
        _ => "Something went wrong. Please try again."
    };
}
