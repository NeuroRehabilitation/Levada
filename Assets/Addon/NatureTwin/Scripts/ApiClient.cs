using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

/// <summary>
/// Real-time conditions from the Nature Twin API, for the main menu (e.g. "HMD or KAVE").
///
/// Every few minutes it downloads the latest reading for the levada (base_url) and, while following the
/// real conditions, sets the menu's selectors to match:
///   - Time:    the current local time (kept between Earliest and Latest Hour so the scene is never dark)
///   - Weather: from the reported conditions ("Light rain", "Nevoeiro", ...), or from the measured rain,
///              visibility and cloud cover when the text isn't recognised
///   - Wind:    the wind level (WindLevel.cs) whose speed is closest to the measured wind
/// The values go into Settings exactly like a manual choice, so TimelineSetter, WeatherApplier and
/// WindApplier apply them when the next scene loads.
///
/// Pressing an arrow on a selector takes that selector back to manual (it stays manual after coming back
/// to the menu). UseRealConditions() - e.g. on a "Real-time" button - makes everything follow again.
///
/// Setup: drag the "Nature Twin API" prefab into the menu scene. Optional: a UI Button whose OnClick
/// calls ApiClient.UseRealConditions, and a TextMeshPro text in "Timer Text" to show the reading.
/// </summary>
public class ApiClient : MonoBehaviour
{
    [Header("API")]
    [Tooltip("Endpoint that returns the report of one levada (location, current, today, ...).")]
    [SerializeField]
    private string base_url = "http://127.0.0.1:5000/levada/Levada das 25 Fontes";

    [Tooltip("Sent in the X-API-Key header.")]
    [SerializeField]
    private string apiKey = "my-api-key-123";

    [Tooltip("Only used if the endpoint returns a list of levadas: the one whose name contains this is used.")]
    [SerializeField]
    private string levadaName = "25 Fontes";

    [Tooltip("How often a new reading is downloaded, in minutes.")]
    [Min(0.5f)]
    public float refreshMinutes = 5f;

    [Header("Real-time")]
    [Tooltip("When the menu opens for the first time, follow the real conditions straight away. " +
             "If off, nothing changes until UseRealConditions() is called.")]
    public bool followOnStart = true;
    public bool useRealTime = true;
    public bool useRealWeather = true;
    public bool useRealWind = true;

    [Tooltip("The real time is kept between these two hours so the scene is never in the dark.")]
    [Range(0f, 24f)] public float earliestHour = 7f;
    [Range(0f, 24f)] public float latestHour = 18f;

    [Header("Weather from measurements (used when the conditions text isn't recognised)")]
    [Tooltip("Rain (mm) in a reading from which it counts as Light Rain / Medium Rain / Storm.")]
    public float lightRainMm = 0.1f;
    public float mediumRainMm = 2.5f;
    public float stormRainMm = 7.6f;
    [Tooltip("Below this visibility (km) it is Fog.")]
    public float fogVisibilityKm = 1f;
    [Tooltip("If the visibility isn't reported: from this humidity (%) it is Fog (the levada is inside the cloud).")]
    [Range(0f, 100f)] public float fogHumidityPct = 98f;
    [Tooltip("From this cloud cover (%) it is Overcast instead of Clear Sky.")]
    [Range(0f, 100f)] public float overcastCloudPct = 70f;
    [Tooltip("Rain at or below this temperature (°C) is shown as Snow.")]
    public float snowAtOrBelowC = 1f;

    [Header("Optional")]
    [Tooltip("Shows the latest reading, e.g. \"Real-time | 14:32 | 17.2 °C | 82 % | 12 km/h | Light rain\".")]
    public TextMeshProUGUI timerText;

    [Header("Latest reading (read only)")]
    public float realTime = 0f;           // local hour at the levada, e.g. 14.5 = 14:30
    public float realHumidity = 0f;       // %
    public float realWindSpeed = 0f;      // km/h
    public float realTemperature = 0f;    // °C
    public float realPrecipitation = 0f;  // mm
    public string realConditions = "";
    public WeatherType realWeather = WeatherType.Default;
    public WindLevel realWind = WindLevel.Default;

    /// <summary>The latest reading, or null until the first download succeeds.</summary>
    public Current Latest { get; private set; }
    public bool HasData { get { return Latest != null; } }

    // Static so the choice survives going into a scene and back to the menu (like Settings).
    private static bool s_initialised;
    private static bool s_followTime, s_followWeather, s_followWind;

    public static bool FollowingTime { get { return s_followTime; } }
    public static bool FollowingWeather { get { return s_followWeather; } }
    public static bool FollowingWind { get { return s_followWind; } }

    private bool m_busy;
    private string m_timeZone;
    private bool m_timeZoneFailed;
    private string m_error;
    private readonly List<KeyValuePair<Button, UnityEngine.Events.UnityAction>> m_hooks =
        new List<KeyValuePair<Button, UnityEngine.Events.UnityAction>>();

    // ------------------------------------------------------------------

    private void OnEnable()
    {
        if (!s_initialised)
        {
            s_initialised = true;
            s_followTime = followOnStart && useRealTime;
            s_followWeather = followOnStart && useRealWeather;
            s_followWind = followOnStart && useRealWind;
        }

        HookSelectorButtons();
        StartCoroutine(RefreshLoop());
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        m_busy = false;
        UnhookSelectorButtons();
    }

    private IEnumerator RefreshLoop()
    {
        yield return null; // let the selectors' Start() run first, they reset Settings.SelectedTime

        if (s_followTime)
            RealTime(null); // straight away, without waiting for the download

        while (true)
        {
            yield return StartCoroutine(GetData(base_url));

            // The clock doesn't need the API, so the time keeps following even if the download failed.
            if (s_followTime)
                RealTime(null);

            UpdateStatus();
            yield return new WaitForSecondsRealtime(Mathf.Max(0.5f, refreshMinutes) * 60f);
        }
    }

    // ------------------------------------------------------------------
    // Buttons (UI OnClick)
    // ------------------------------------------------------------------

    /// <summary>For a "Real-time" button: follow the real time, weather and wind again, starting now.</summary>
    public void UseRealConditions()
    {
        s_initialised = true;
        s_followTime = useRealTime;
        s_followWeather = useRealWeather;
        s_followWind = useRealWind;

        if (s_followTime) RealTime(null);
        if (HasData) ApplyFollowed();
        UpdateStatus();

        if (isActiveAndEnabled && !m_busy)
            StartCoroutine(GetData(base_url)); // fresh reading, applied when it arrives
    }

    /// <summary>Stop following the real conditions. The selectors keep what they show now.</summary>
    public void StopRealConditions()
    {
        s_initialised = true;
        s_followTime = s_followWeather = s_followWind = false;
        UpdateStatus();
    }

    /// <summary>Download a new reading now (applied if following). extra_url is added to the end of base_url.</summary>
    public void GetAPIData(string extra_url = null)
    {
        if (!isActiveAndEnabled || m_busy) return;

        string url = string.IsNullOrEmpty(extra_url)
            ? base_url
            : base_url.TrimEnd('/') + "/" + extra_url.TrimStart('/');
        StartCoroutine(GetData(url));
    }

    /// <summary>Set the time to the real local time (clamped to Earliest/Latest Hour). The selector may be null.</summary>
    public void RealTime(TimeSelector ts)
    {
        realTime = LocalHourAtLevada();
        float hour = Mathf.Clamp(realTime, Mathf.Min(earliestHour, latestHour), Mathf.Max(earliestHour, latestHour));

        Settings.SelectedTime = hour;
        if (ts != null)
            ts.SetTime(hour);
        else
            foreach (TimeSelector selector in TimeSelectors())
                selector.SetTime(hour);
    }

    /// <summary>Set the weather to the one in the latest reading. The selector may be null.</summary>
    public void RealWeather(WeatherSelector ws)
    {
        if (!HasData)
        {
            Debug.LogWarning("[NatureTwin] No reading from the API yet, so the real weather isn't known.");
            return;
        }

        Settings.SelectedWeather = realWeather;
        if (ws != null)
            ws.SelectWeather((int)realWeather);
        else
            foreach (WeatherSelector selector in FindAll<WeatherSelector>())
                selector.SelectWeather((int)realWeather);
    }

    /// <summary>Set the wind to the level closest to the latest reading. The selector may be null.</summary>
    public void RealWind(WindSelector wis)
    {
        if (!HasData)
        {
            Debug.LogWarning("[NatureTwin] No reading from the API yet, so the real wind isn't known.");
            return;
        }

        Settings.SelectedWind = realWind;
        if (wis != null)
            wis.SelectWind((int)realWind);
        else
            foreach (WindSelector selector in FindAll<WindSelector>())
                selector.SelectWind((int)realWind);
    }

    // ------------------------------------------------------------------
    // Download
    // ------------------------------------------------------------------

    private IEnumerator GetData(string url)
    {
        if (m_busy) yield break;
        m_busy = true;

        string json = null;
        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            request.timeout = 20;
            if (!string.IsNullOrEmpty(apiKey))
                request.SetRequestHeader("X-API-Key", apiKey);

            yield return request.SendWebRequest();

            if (request.result == UnityWebRequest.Result.Success)
            {
                json = request.downloadHandler.text;
            }
            else
            {
                m_error = request.error;
                string hint = url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                    ? " (plain http: Player Settings > Other Settings > 'Allow downloads over HTTP' must allow it)"
                    : "";
                Debug.LogWarning($"[NatureTwin] Couldn't get the real conditions from {url}: " +
                                 $"{request.error} {request.downloadHandler?.text}{hint}");
            }
        }

        m_busy = false;
        if (json == null)
        {
            UpdateStatus();
            yield break;
        }

        NatureTwinApi report = Parse(json);
        if (report == null)
        {
            m_error = "unexpected answer from the API";
            Debug.LogWarning("[NatureTwin] The API answered, but without a \"current\" reading. Is base_url the " +
                             "endpoint of one levada? Answer: " + Shorten(json, 400));
            UpdateStatus();
            yield break;
        }

        m_error = null;
        Use(report);
    }

    /// <summary>Reads the report. Also accepts a list of levadas, then the one matching levadaName is used.</summary>
    private NatureTwinApi Parse(string json)
    {
        try
        {
            string trimmed = json.TrimStart();
            if (trimmed.StartsWith("["))
            {
                NatureTwinList list = JsonUtility.FromJson<NatureTwinList>("{\"items\":" + trimmed + "}");
                if (list == null || list.items == null || list.items.Count == 0) return null;

                foreach (NatureTwinApi item in list.items)
                {
                    if (item != null && item.current != null && item.location != null &&
                        !string.IsNullOrEmpty(item.location.name) && !string.IsNullOrEmpty(levadaName) &&
                        item.location.name.IndexOf(levadaName, StringComparison.OrdinalIgnoreCase) >= 0)
                        return item;
                }
                foreach (NatureTwinApi item in list.items)
                {
                    if (item != null && item.current != null) return item;
                }
                return null;
            }

            if (!json.Contains("\"current\"")) return null;
            NatureTwinApi report = JsonUtility.FromJson<NatureTwinApi>(json);
            return report != null && report.current != null ? report : null;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[NatureTwin] Couldn't read the API answer: " + e.Message);
            return null;
        }
    }

    private void Use(NatureTwinApi report)
    {
        Current cur = report.current;
        Latest = cur;
        m_timeZone = report.location != null ? report.location.timezone : null;

        realHumidity = cur.humidity_pct;
        realWindSpeed = cur.wind_kph;
        realTemperature = cur.temperature_c;
        realPrecipitation = cur.precipitation_mm;
        realConditions = cur.conditions ?? "";
        realTime = LocalHourAtLevada();
        realWeather = WeatherFrom(cur);
        realWind = WindFromSpeed(cur.wind_kph);

        string place = report.location != null && !string.IsNullOrEmpty(report.location.name) ? report.location.name : "levada";
        Debug.Log($"[NatureTwin] {place}: {Describe(cur)} -> weather {WeatherTypeInfo.DisplayName(realWeather)}, " +
                  $"wind {WindLevelInfo.DisplayName(realWind)}");

        ApplyFollowed();
        UpdateStatus();
    }

    private void ApplyFollowed()
    {
        if (s_followTime) RealTime(null);
        if (s_followWeather) RealWeather(null);
        if (s_followWind) RealWind(null);
    }

    // ------------------------------------------------------------------
    // Reading -> menu values
    // ------------------------------------------------------------------

    /// <summary>Weather for a reading: the conditions text, unless the station measures rain the text doesn't mention.</summary>
    public WeatherType WeatherFrom(Current cur)
    {
        WeatherType fromText = WeatherFromConditions(cur.conditions);
        WeatherType measured = WeatherFromMeasurements(cur);

        if (fromText == WeatherType.Default) return measured;   // text missing or not recognised
        if (IsWet(measured) && !IsWet(fromText)) return measured; // it's raining at the station right now
        return fromText;
    }

    /// <summary>
    /// Weather from a conditions text, in English (e.g. WeatherAPI, "Moderate rain") or Portuguese
    /// (e.g. IPMA, "Chuva fraca"). Default if it isn't recognised.
    /// </summary>
    public static WeatherType WeatherFromConditions(string conditions)
    {
        string c = Simplify(conditions);
        if (c.Length == 0) return WeatherType.Default;

        bool thunder = Has(c, "thunder", "storm", "trovoada", "tempestade", "hail", "granizo");
        bool snow = Has(c, "snow", "sleet", "blizzard", "ice pellets", "neve");
        bool rain = Has(c, "rain", "drizzle", "shower", "chuva", "chuvisco", "aguaceiro", "precipita");
        bool onlyPossible = Has(c, "possible", "nearby", "possive", "chance"); // "Patchy rain possible"

        if (!onlyPossible)
        {
            if (thunder) return WeatherType.Storm;
            if (snow) return WeatherType.Snow;
            if (rain)
            {
                if (c.Contains("moderate or heavy")) return WeatherType.MediumRain; // WeatherAPI showers
                if (Has(c, "heavy", "torrential", "violent", "forte", "intens")) return WeatherType.Storm;
                if (Has(c, "moderate", "moderad")) return WeatherType.MediumRain;
                return WeatherType.LightRain;
            }
        }

        if (Has(c, "fog", "mist", "nevoeiro", "neblina", "nevoa", "bruma")) return WeatherType.Fog;

        if (thunder || snow || rain) return WeatherType.Overcast; // only "possible": cloudy, not falling yet
        if (Has(c, "partly", "pouco nublado", "parcialmente")) return WeatherType.ClearSky;
        if (Has(c, "overcast", "cloud", "nublado", "encoberto", "nuvens", "nebulosidade")) return WeatherType.Overcast;
        if (Has(c, "clear", "sunny", "fair", "limpo", "ensolarado")) return WeatherType.ClearSky;

        return WeatherType.Default;
    }

    /// <summary>Weather from the measured rain, temperature, visibility and cloud cover.</summary>
    public WeatherType WeatherFromMeasurements(Current cur)
    {
        float rain = cur.precipitation_mm;
        if (rain >= lightRainMm)
        {
            if (cur.temperature_c <= snowAtOrBelowC) return WeatherType.Snow;
            if (rain >= stormRainMm) return WeatherType.Storm;
            if (rain >= mediumRainMm) return WeatherType.MediumRain;
            return WeatherType.LightRain;
        }

        // 0 means "not reported" for visibility, so only a positive value counts.
        if (cur.visibility_km > 0f && cur.visibility_km < fogVisibilityKm) return WeatherType.Fog;
        if (cur.visibility_km <= 0f && cur.humidity_pct >= fogHumidityPct) return WeatherType.Fog; // inside the cloud
        if (cur.cloud_cover_pct >= overcastCloudPct) return WeatherType.Overcast;
        return WeatherType.ClearSky;
    }

    /// <summary>The wind level whose speed (WindLevel.cs) is closest to the measured wind.</summary>
    public static WindLevel WindFromSpeed(float kmh)
    {
        WindLevel best = WindLevel.Calm;
        float bestDifference = float.MaxValue;

        foreach (WindLevel level in Enum.GetValues(typeof(WindLevel)))
        {
            if (level == WindLevel.Default) continue;

            float difference = Mathf.Abs(WindLevelInfo.Preset(level).speedKmh - kmh);
            if (difference < bestDifference)
            {
                bestDifference = difference;
                best = level;
            }
        }
        return best;
    }

    private static bool IsWet(WeatherType weather)
    {
        return weather == WeatherType.LightRain || weather == WeatherType.MediumRain ||
               weather == WeatherType.Storm || weather == WeatherType.Snow;
    }

    /// <summary>Local hour at the levada (its time zone if this PC knows it, otherwise the PC's clock).</summary>
    private float LocalHourAtLevada()
    {
        DateTime now = DateTime.Now;
        if (!string.IsNullOrEmpty(m_timeZone) && !m_timeZoneFailed)
        {
            try
            {
                now = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, m_timeZone);
            }
            catch (Exception)
            {
                m_timeZoneFailed = true; // e.g. "Atlantic/Madeira" isn't known on some Windows setups
                now = DateTime.Now;
            }
        }
        return now.Hour + now.Minute / 60f;
    }

    // ------------------------------------------------------------------
    // Selectors: find them, and notice when someone changes one by hand
    // ------------------------------------------------------------------

    private static T[] FindAll<T>() where T : MonoBehaviour
    {
        // Include inactive ones: the menu has a panel for KAVE and one for HMD.
        return FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
    }

    /// <summary>Only real Time Selectors: the copy on "User ID" has no buttons and must not show a time.</summary>
    private static List<TimeSelector> TimeSelectors()
    {
        var result = new List<TimeSelector>();
        foreach (TimeSelector selector in FindAll<TimeSelector>())
        {
            if (selector.leftButton != null && selector.rightButton != null)
                result.Add(selector);
        }
        return result;
    }

    private void HookSelectorButtons()
    {
        UnhookSelectorButtons();

        foreach (TimeSelector s in TimeSelectors())
            Hook(s.leftButton, s.rightButton, () => ManualChoice(ref s_followTime, "time"));
        foreach (WeatherSelector s in FindAll<WeatherSelector>())
            Hook(s.leftButton, s.rightButton, () => ManualChoice(ref s_followWeather, "weather"));
        foreach (WindSelector s in FindAll<WindSelector>())
            Hook(s.leftButton, s.rightButton, () => ManualChoice(ref s_followWind, "wind"));
    }

    private void Hook(Button left, Button right, UnityEngine.Events.UnityAction action)
    {
        foreach (Button button in new[] { left, right })
        {
            if (button == null) continue;
            button.onClick.AddListener(action);
            m_hooks.Add(new KeyValuePair<Button, UnityEngine.Events.UnityAction>(button, action));
        }
    }

    private void UnhookSelectorButtons()
    {
        foreach (var hook in m_hooks)
        {
            if (hook.Key != null)
                hook.Key.onClick.RemoveListener(hook.Value);
        }
        m_hooks.Clear();
    }

    private void ManualChoice(ref bool following, string what)
    {
        if (!following) return;
        following = false;
        Debug.Log($"[NatureTwin] The {what} was changed by hand, so it no longer follows the real conditions. " +
                  "UseRealConditions() makes it follow again.");
        UpdateStatus();
    }

    // ------------------------------------------------------------------
    // Status text
    // ------------------------------------------------------------------

    private void UpdateStatus()
    {
        if (timerText == null) return;

        string mode;
        var following = new List<string>();
        if (s_followTime) following.Add("time");
        if (s_followWeather) following.Add("weather");
        if (s_followWind) following.Add("wind");

        int offered = (useRealTime ? 1 : 0) + (useRealWeather ? 1 : 0) + (useRealWind ? 1 : 0);
        if (following.Count == 0) mode = "Manual";
        else if (following.Count == offered) mode = "Real-time";
        else mode = "Real-time (" + string.Join(", ", following) + ")";

        string reading;
        if (HasData)
            reading = Describe(Latest);
        else if (m_error != null)
            reading = "real conditions unavailable (" + m_error + ")";
        else
            reading = "getting real conditions...";

        timerText.text = mode + "  |  " + reading;
    }

    private string Describe(Current cur)
    {
        var parts = new List<string>
        {
            FormatHour(realTime),
            cur.temperature_c.ToString("0.#", CultureInfo.InvariantCulture) + " °C",
            cur.humidity_pct.ToString("0", CultureInfo.InvariantCulture) + " %",
            cur.wind_kph.ToString("0", CultureInfo.InvariantCulture) + " km/h"
        };
        if (!string.IsNullOrEmpty(cur.conditions)) parts.Add(cur.conditions);
        if (cur.minutes_ago > 90) parts.Add($"reading from {cur.minutes_ago / 60} h {cur.minutes_ago % 60} min ago");
        return string.Join("  |  ", parts);
    }

    private static string FormatHour(float time)
    {
        int hours = Mathf.FloorToInt(time);
        int minutes = Mathf.RoundToInt((time - hours) * 60f);
        if (minutes == 60) { hours++; minutes = 0; }
        return hours.ToString("00") + ":" + minutes.ToString("00");
    }

    // ------------------------------------------------------------------
    // Text helpers
    // ------------------------------------------------------------------

    /// <summary>Lower case without accents, so "Névoa" and "nevoa" match.</summary>
    private static string Simplify(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";

        string lower = text.ToLowerInvariant();
        try
        {
            string decomposed = lower.Normalize(NormalizationForm.FormD);
            var result = new StringBuilder(decomposed.Length);
            foreach (char ch in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                    result.Append(ch);
            }
            return result.ToString();
        }
        catch (Exception)
        {
            return lower;
        }
    }

    private static bool Has(string text, params string[] words)
    {
        foreach (string word in words)
        {
            if (text.Contains(word)) return true;
        }
        return false;
    }

    private static string Shorten(string text, int length)
    {
        if (string.IsNullOrEmpty(text)) return "(empty)";
        return text.Length <= length ? text : text.Substring(0, length) + "...";
    }

    [Serializable]
    public class NatureTwinList
    {
        public List<NatureTwinApi> items;
    }
}
