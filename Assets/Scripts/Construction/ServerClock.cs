
using System;
using System.Collections;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;

// FR-29: Trusted time for construction timers.
//
// Server time is used instead of the local PC clock to prevent
// players from manipulating construction timers.
//
// Communication uses HTTPS only.
// Unity's default TLS certificate validation is preserved.

public class ServerClock : MonoBehaviour
{
    // Time sources in priority order.
    static readonly string WorldTimeApi =
        "https://worldtimeapi.org/api/timezone/Europe/Bratislava";

    static readonly string[] DateHeaderSources =
    {
        "https://www.google.com",
        "https://www.cloudflare.com",
        "https://www.microsoft.com",
    };

    const int RequestTimeout = 6;
    const float RetryInterval = 10f;
    const float ResyncInterval = 600f;
    const int EditorFallbackAfterAttempts = 2;

    static ServerClock instance;

    static bool synced;
    static double syncedUnix;
    static double syncedRealtime;
    static string source = "";
    static bool usingLocalFallback;

    public static event Action Synced;

    public static bool IsSynced => synced;

    public static double NowUnix =>
        synced
            ? syncedUnix + (Time.realtimeSinceStartupAsDouble - syncedRealtime)
            : 0.0;

    public static DateTime BratislavaNow =>
        synced ? ToBratislava(NowUnix) : DateTime.MinValue;

    public static string Source => source;
    public static bool UsingLocalFallback => usingLocalFallback;

    // ============================================================
    // NFR-18: SECURE HTTPS REQUEST CREATION
    // ============================================================

    /// <summary>
    /// Creates an HTTPS-only request.
    /// Uses Unity's default certificate validation.
    /// TLS protocol negotiation is handled by Unity's networking backend.
    /// </summary>
    static UnityWebRequest CreateSecureRequest(string url, bool head = false)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri uri) ||
            !string.Equals(
                uri.Scheme,
                Uri.UriSchemeHttps,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "ServerClock: Only HTTPS connections are allowed. URL: " + url);
        }

        UnityWebRequest request = head
            ? UnityWebRequest.Head(uri.AbsoluteUri)
            : UnityWebRequest.Get(uri.AbsoluteUri);

        // Preserve Unity's default certificate validation.
        // Never bypass certificate validation.
        request.certificateHandler = null;

        return request;
    }

    // ============================================================
    // INITIALIZATION
    // ============================================================

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        instance = null;
        synced = false;
        syncedUnix = 0.0;
        syncedRealtime = 0.0;
        source = "";
        usingLocalFallback = false;
        Synced = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Bootstrap()
    {
        EnsureExists();
    }

    public static void EnsureExists()
    {
        if (instance != null)
            return;

        var go = new GameObject("ServerClock");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<ServerClock>();
    }

    public static void RequestResync()
    {
        EnsureExists();
        instance.resyncNow = true;
    }

    bool resyncNow;
    int failedAttempts;

    void Start()
    {
        StartCoroutine(SyncLoop());
    }

    void OnApplicationFocus(bool focus)
    {
        if (focus)
            resyncNow = true;
    }

    void OnApplicationPause(bool paused)
    {
        if (!paused)
            resyncNow = true;
    }

    // ============================================================
    // SYNCHRONIZATION LOOP
    // ============================================================

    IEnumerator SyncLoop()
    {
        while (true)
        {
            yield return TrySync();

            float wait =
                synced && !usingLocalFallback
                    ? ResyncInterval
                    : RetryInterval;

            float until = Time.realtimeSinceStartup + wait;

            resyncNow = false;

            while (Time.realtimeSinceStartup < until && !resyncNow)
                yield return null;
        }
    }

    IEnumerator TrySync()
    {
        // 1. Primary time server: WorldTimeAPI

        double sent = Time.realtimeSinceStartupAsDouble;

        using (var request = CreateSecureRequest(WorldTimeApi))
        {
            request.timeout = RequestTimeout;

            yield return request.SendWebRequest();

            if (request.result == UnityWebRequest.Result.Success &&
                TryParseUnixTime(request.downloadHandler.text, out double unix))
            {
                Apply(
                    unix,
                    sent,
                    "worldtimeapi.org (Europe/Bratislava)");

                yield break;
            }
        }

        // 2. Fallback: HTTP Date response header over HTTPS

        foreach (var url in DateHeaderSources)
        {
            sent = Time.realtimeSinceStartupAsDouble;

            using (var request = CreateSecureRequest(url, head: true))
            {
                request.timeout = RequestTimeout;

                yield return request.SendWebRequest();

                // Even an error response can contain a valid Date header.
                string header = request.GetResponseHeader("Date");

                if (!string.IsNullOrEmpty(header) &&
                    DateTime.TryParse(
                        header,
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal |
                        DateTimeStyles.AssumeUniversal,
                        out var date))
                {
                    double unix =
                        (date - new DateTime(
                            1970, 1, 1, 0, 0, 0, DateTimeKind.Utc))
                        .TotalSeconds;

                    Apply(unix, sent, url);

                    yield break;
                }
            }
        }

        failedAttempts++;

        Debug.LogWarning(
            "ServerClock: Failed to obtain server time (attempt " +
            failedAttempts +
            "). Construction timers are waiting for an internet connection.");

#if UNITY_EDITOR
        // Local PC time is allowed only for offline Editor testing.
        // It is never used as a fallback in the game build.

        if (!synced &&
            failedAttempts >= EditorFallbackAfterAttempts)
        {
            double pcUnix =
                (DateTime.UtcNow -
                 new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc))
                .TotalSeconds;

            Apply(
                pcUnix,
                Time.realtimeSinceStartupAsDouble,
                "PC time (Editor only, offline)");

            usingLocalFallback = true;

            Debug.LogWarning(
                "ServerClock: EDITOR offline - temporarily using PC time. " +
                "This fallback is not used in builds.");
        }
#endif
    }

    // ============================================================
    // APPLY SERVER TIME
    // ============================================================

    static void Apply(double serverUnix, double sentRealtime, string from)
    {
        double now = Time.realtimeSinceStartupAsDouble;

        double latency =
            Math.Max(0.0, (now - sentRealtime) * 0.5);

        double serverNow = serverUnix + latency;

        if (synced && !usingLocalFallback)
        {
            // Prevent server time from moving backwards.
            double current = NowUnix;

            if (serverNow < current)
                serverNow = current;
        }

        bool first = !synced || usingLocalFallback;

        syncedUnix = serverNow;
        syncedRealtime = now;
        synced = true;
        usingLocalFallback = false;
        source = from;

        if (instance != null)
            instance.failedAttempts = 0;

        if (first)
        {
            Debug.Log(
                "ServerClock: Server time synchronized from " +
                from +
                " = " +
                ToBratislava(serverNow).ToString("dd.MM.yyyy HH:mm:ss") +
                " (Bratislava)");
        }

        Synced?.Invoke();
    }

    // ============================================================
    // JSON TIME PARSING
    // ============================================================

    static readonly Regex UnixTimeRegex =
        new Regex("\"unixtime\"\\s*:\\s*(\\d+)");

    static bool TryParseUnixTime(string json, out double unix)
    {
        unix = 0.0;

        if (string.IsNullOrEmpty(json))
            return false;

        var match = UnixTimeRegex.Match(json);

        return match.Success &&
               double.TryParse(
                   match.Groups[1].Value,
                   NumberStyles.Integer,
                   CultureInfo.InvariantCulture,
                   out unix);
    }

    // ============================================================
    // BRATISLAVA TIME ZONE
    // ============================================================

    public static DateTime ToBratislava(double unix)
    {
        var utc = new DateTime(
            1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)
            .AddSeconds(unix);

        int offset = IsEuSummerTime(utc) ? 2 : 1;

        return DateTime.SpecifyKind(
            utc.AddHours(offset),
            DateTimeKind.Unspecified);
    }

    static bool IsEuSummerTime(DateTime utc)
    {
        var start = LastSunday(utc.Year, 3).AddHours(1);
        var end = LastSunday(utc.Year, 10).AddHours(1);

        return utc >= start && utc < end;
    }

    static DateTime LastSunday(int year, int month)
    {
        var last = new DateTime(
            year,
            month,
            DateTime.DaysInMonth(year, month),
            0,
            0,
            0,
            DateTimeKind.Utc);

        return last.AddDays(-(int)last.DayOfWeek);
    }
}
