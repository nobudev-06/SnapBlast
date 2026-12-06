using System.Security.Cryptography;
using System.Text;

namespace SnapBlast.Services;

// Account ID comes from the authenticated server response, never the display name.
public static class StudyProfile
{
    public static string Key { get; private set; } = "signed_out";
    public static bool IsActive => Key != "signed_out";
    public static void SignIn(string userId)
    {
        if (string.IsNullOrWhiteSpace(userId)) throw new InvalidOperationException("The server did not return an account ID. Sign in again after updating the API.");
        Key = "account_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(userId)));
    }
    public static void Offline() => Key = "offline";
    public static void SignOut() => Key = "signed_out";
    public static string FileFor(string key, string name)
    {
        if (key == "signed_out") throw new InvalidOperationException("Sign in or continue offline first.");
        // Legacy data had no owner. Keep it in the offline workspace; never claim it for an account.
        if (key == "offline") return Path.Combine(FileSystem.AppDataDirectory, name);
        var directory = Path.Combine(FileSystem.AppDataDirectory, "study_profiles", key);
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, name);
    }
    public static void Require(string key)
    {
        if (!IsActive || Key != key) throw new InvalidOperationException("Your study profile changed. Open the quiz again.");
    }
}
