namespace YtMusicPlayer.YouTube.Takeout;

// One entry of "watch-history.json" from Google Takeout (YouTube and YouTube Music → history).
// Example:
// {"header":"YouTube Music","title":"Watched Believer","titleUrl":"https://music.youtube.com/watch?v=7wtfhZwyrcc",
//  "subtitles":[{"name":"Imagine Dragons - Topic","url":"..."}],"time":"2024-03-01T18:20:00.123Z","products":["YouTube"]}

internal sealed record TakeoutEntry(
    string? Header,
    string? Title,
    string? TitleUrl,
    IReadOnlyList<TakeoutSubtitle>? Subtitles,
    DateTimeOffset? Time,
    IReadOnlyList<TakeoutDetail>? Details);

internal sealed record TakeoutSubtitle(string? Name);

internal sealed record TakeoutDetail(string? Name);
