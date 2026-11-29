// Makes a new invite code for the owner's Google project (see InviteCodes):
// reads the git-ignored client files, encrypts them with a new random code into
// invite/google-client.enc, and prints the code. Commit and push the file: the new code works
// from then on, the old one no longer does (devices that already used it keep working).
//
//   dotnet run --project tools/YtMusicPlayer.InviteTool [repository folder]
using YtMusicPlayer.YouTube.Auth;

var root = args.Length > 0 ? args[0] : FindRepositoryRoot(Directory.GetCurrentDirectory());
var appFolder = Path.Combine(root, "src", "YtMusicPlayer");
var desktop = ReadClient(Path.Combine(appFolder, "google-client.local.json"), isAndroid: false);
var android = ReadClient(Path.Combine(appFolder, "google-client.android.local.json"), isAndroid: true);
if (desktop is null && android is null)
{
    Console.Error.WriteLine("Neither google-client.local.json nor google-client.android.local.json was found in " + appFolder);
    return 1;
}

var code = InviteCodes.NewCode();
var output = Path.Combine(root, "invite", "google-client.enc");
Directory.CreateDirectory(Path.GetDirectoryName(output)!);
File.WriteAllText(output, InviteCodes.Encrypt(new InvitePayload(desktop, android), code));

// Checked by opening it again, the way the app will.
var check = InviteCodes.Decrypt(File.ReadAllText(output), code);
if (check.Desktop != desktop || check.Android != android)
{
    Console.Error.WriteLine("The written file does not open again; nothing to commit.");
    return 1;
}

Console.WriteLine($"Clients in the invite: {(desktop is null ? "" : "Windows ")}{(android is null ? "" : "Android")}");
Console.WriteLine($"Written: {output}");
Console.WriteLine();
Console.WriteLine("New invite code:");
Console.WriteLine();
Console.WriteLine("    " + code);
Console.WriteLine();
Console.WriteLine("Commit and push invite/google-client.enc; then the new code works and the old one no longer does.");
return 0;

static string? ReadClient(string path, bool isAndroid)
{
    if (!File.Exists(path))
    {
        return null;
    }

    var json = File.ReadAllText(path);
    using var stream = File.OpenRead(path);
    var secrets = GoogleClientSecrets.Parse(stream); // throws when the file is not a client
    if (isAndroid != (secrets.ClientSecret is null))
    {
        throw new InvalidDataException($"{Path.GetFileName(path)} is not the expected kind of client.");
    }

    return json;
}

static string FindRepositoryRoot(string start)
{
    for (var folder = new DirectoryInfo(start); folder is not null; folder = folder.Parent)
    {
        if (File.Exists(Path.Combine(folder.FullName, "YtMusicPlayer.sln")))
        {
            return folder.FullName;
        }
    }

    throw new DirectoryNotFoundException("Run this inside the repository, or pass its folder.");
}
