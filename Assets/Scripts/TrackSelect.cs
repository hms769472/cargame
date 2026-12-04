using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>
/// The three selectable tracks.
///
/// 0 = City Highway  - endless procedural road (the original game)
/// 1 = Forest Dirt Road - static imported scene, centre-line baked in JSON
/// 2 = Tahiti Dirt Track - static imported scene, centre-line baked in JSON
///
/// The JSON files live in Resources/TrackPaths and are produced by the editor
/// tool Tools > Extract Track Paths from the imported track meshes.
/// </summary>
public static class TrackSelect
{
    public const string PrefKey = "drive.track.index";

    public static readonly string[] Names =
    {
        "CITY HIGHWAY",
        "FOREST DIRT ROAD",
        "TAHITI DIRT TRACK"
    };

    public static readonly string[] Subtitles =
    {
        "Endless procedural highway",
        "Baked forest road - 450 m climb",
        "Baked island circuit - 1.8 km"
    };

    public static int Index
    {
        get => Mathf.Clamp(PlayerPrefs.GetInt(PrefKey, 0), 0, 2);
        set
        {
            if (value == Index) return;
            PlayerPrefs.SetInt(PrefKey, value);
            PlayerPrefs.Save();
        }
    }

    /// <summary>true = the imported scene IS the world (no procedural road).</summary>
    public static bool IsStatic(int index) => index >= 1;
    public static bool IsStaticTrack => IsStatic(Index);

    /// <summary>Resources path of the track world prefab.</summary>
    public static string PrefabPath(int index) => index == 1 ? "TrackPrefabs/Track_Forest" : "TrackPrefabs/Track_Tahiti";

    static string ResourceName(int index) => index == 1 ? "TrackPaths/forest" : "TrackPaths/tahiti";

    /// <summary>World prefab of a static track (cloned at the origin).</summary>
    public static GameObject LoadPrefab(int index)
        => IsStatic(index) ? Resources.Load<GameObject>(PrefabPath(index)) : null;

    public class Data
    {
        public string name;
        public float halfWidth = 3f;
        public readonly List<Vector3> points = new List<Vector3>();
    }

    /// <summary>Loads the extracted centre-line of a static track.</summary>
    public static Data Load(int index)
    {
        if (!IsStatic(index)) return null;
        var asset = Resources.Load<TextAsset>(ResourceName(index));
        if (asset == null)
        {
            Debug.LogError("[Track] missing " + ResourceName(index) + ".json - run Tools > Extract Track Paths");
            return null;
        }
        return Parse(asset.text);
    }

    /// <summary>
    /// Minimal parser: {"name":..,"halfWidth":..,"points":[[x,y,z],...]}
    /// (JsonUtility cannot handle nested arrays, so numbers are read directly.)
    /// </summary>
    static Data Parse(string json)
    {
        var data = new Data();
        int hw = json.IndexOf("halfWidth", System.StringComparison.Ordinal);
        if (hw >= 0)
        {
            int colon = json.IndexOf(':', hw);
            int end = colon + 1;
            while (end < json.Length && (char.IsDigit(json[end]) || json[end] == '-' || json[end] == '.')) end++;
            float.TryParse(json.Substring(colon + 1, end - colon - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out data.halfWidth);
        }

        int i = json.IndexOf("[[", System.StringComparison.Ordinal);
        if (i < 0) i = json.IndexOf('[', System.StringComparison.Ordinal);
        while (i >= 0 && i < json.Length - 2)
        {
            int close = json.IndexOf(']', i + 1);
            if (close < 0) break;
            var nums = json.Substring(i + 1, close - i - 1).Split(',');
            if (nums.Length >= 3 &&
                float.TryParse(nums[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) &&
                float.TryParse(nums[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y) &&
                float.TryParse(nums[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
            {
                data.points.Add(new Vector3(x, y, z));
            }
            int next = json.IndexOf('[', close + 1);
            if (next < 0) break;
            i = next;
        }
        return data;
    }
}
