using System.Collections;
using UnityEngine;

/// <summary>
/// Swaps the visual vehicle model under the player and applies the player's
/// chosen body colour. Driving/collision components stay on the Car root, so
/// changing vehicle never breaks the controller, camera or crash logic.
/// </summary>
[DisallowMultipleComponent]
public class VehicleCustomizer : MonoBehaviour
{
    const string PrefIndex = "drive.vehicle.index";
    const string PrefColor = "drive.vehicle.color";

    [Header("References")]
    public Transform modelRoot;
    public VehicleCatalog catalog;
    public CarController car;
    public ChaseCamera cameraRig;

    [Header("Default look")]
    public Color defaultColor = new Color(0.1f, 0.55f, 1f, 1f);

    GameObject currentModel;
    int selectedIndex = -1;
    Color color = Color.white;

    public int SelectedIndex => selectedIndex;
    public string SelectedName
    {
        get
        {
            var entry = catalog != null ? catalog.Get(selectedIndex) : null;
            return entry != null ? entry.displayName : "Vehicle";
        }
    }
    public Color Color => color;

    void Awake()
    {
        if (car == null) car = GetComponent<CarController>();
        if (cameraRig == null) cameraRig = FindAnyObjectByType<ChaseCamera>();
        if (catalog == null) catalog = Resources.Load<VehicleCatalog>("VehicleCatalog");
        if (modelRoot == null) modelRoot = transform.Find("VehicleModel");
    }

    void Start()
    {
        if (catalog == null || catalog.Count == 0)
        {
            Debug.LogWarning("[VehicleCustomizer] No vehicle catalog found. Run Tools > Setup Driving Features.");
            return;
        }

        int index = PlayerPrefs.GetInt(PrefIndex, 0);
        Color saved = defaultColor;
        string html = PlayerPrefs.GetString(PrefColor, "");
        if (!string.IsNullOrEmpty(html) && ColorUtility.TryParseHtmlString(html, out var parsed))
            saved = parsed;

        Apply(index, saved);
    }

    /// <summary>Rebuilds the model at <paramref name="index"/> with a new colour.</summary>
    public void Apply(int index, Color newColor)
    {
        if (catalog == null || catalog.Count == 0) return;

        index = Mathf.Clamp(index, 0, catalog.Count - 1);
        color = newColor;

        if (index == selectedIndex && currentModel != null)
        {
            SetColor(color);
            return;
        }

        var entry = catalog.Get(index);
        if (entry == null || entry.prefab == null) return;

        if (modelRoot == null)
        {
            var go = new GameObject("VehicleModel");
            go.transform.SetParent(transform, false);
            modelRoot = go.transform;
        }

        for (int i = modelRoot.childCount - 1; i >= 0; i--)
            Destroy(modelRoot.GetChild(i).gameObject);

        currentModel = Instantiate(entry.prefab, modelRoot);
        currentModel.name = entry.displayName + "_Player";
        currentModel.transform.localPosition = Vector3.zero;
        currentModel.transform.localRotation = Quaternion.identity;
        currentModel.transform.localScale = entry.scale;

        NormalizeModel(currentModel, entry);

        selectedIndex = index;
        Recolor();

        PlayerPrefs.SetInt(PrefIndex, selectedIndex);
        PlayerPrefs.Save();

        StartCoroutine(RefreshDrivingParts());
    }

    /// <summary>Recolours the current model without respawning it.</summary>
    public void SetColor(Color newColor)
    {
        color = newColor;
        Recolor();
        PlayerPrefs.SetString(PrefColor, ColorUtility.ToHtmlStringRGBA(color));
        PlayerPrefs.Save();
    }

    IEnumerator RefreshDrivingParts()
    {
        yield return null;

        if (car != null) car.RefreshWheels();
        if (cameraRig != null)
        {
            cameraRig.RefreshVehicleBounds();
            cameraRig.RefreshCarRenderers();
        }
    }

    void NormalizeModel(GameObject model, VehicleCatalog.Entry entry)
    {
        if (model == null) return;

        Bounds b = CalcLocalBounds(model);
        if (b.size.sqrMagnitude < 0.0001f) return;
        Vector3 size = b.size;

        // 1) Fix models that are absurdly tiny (broken import scale like Ford Raptor).
        //    Scale mesh-bearing transforms (not structural nodes with position offsets).
        float maxDim = Mathf.Max(size.x, size.y, size.z);
        if (maxDim < 0.5f)
        {
            float targetLen = 5.2f;
            string n = (entry != null && !string.IsNullOrEmpty(entry.displayName)) ? entry.displayName.ToLowerInvariant() : "";
            if (n.Contains("bus")) targetLen = 12f;
            else if (n.Contains("truck")) targetLen = 7.5f;
            else if (n.Contains("van") || n.Contains("hiace")) targetLen = 4.8f;
            else if (n.Contains("pickup") || n.Contains("raptor") || n.Contains("f-150") || n.Contains("ford")) targetLen = 5.8f;

            float scale = targetLen / Mathf.Max(0.01f, maxDim);
            scale = Mathf.Clamp(scale, 1f, 300f);

            var mfs = model.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < mfs.Length; i++)
            {
                if (mfs[i] == null) continue;
                mfs[i].transform.localScale = mfs[i].transform.localScale * scale;
            }
            var smrs = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < smrs.Length; i++)
            {
                if (smrs[i] == null) continue;
                smrs[i].transform.localScale = smrs[i].transform.localScale * scale;
            }

            b = CalcLocalBounds(model);
            size = b.size;
            if (Mathf.Max(size.x, size.y, size.z) < 0.5f)
            {
                model.transform.localScale = model.transform.localScale * scale;
                b = CalcLocalBounds(model);
                size = b.size;
            }
        }

        // 2) Fix orientation. We want length along Z, height along Y, width along X.
        size = b.size;
        // Standing vertical (height axis ended up as Y? actually if model is "vertical standing" meaning its length is along Y)
        if (size.y > size.x * 1.2f && size.y > size.z * 1.2f)
        {
            // Lay it down: Y (length) -> Z
            model.transform.localRotation = Quaternion.Euler(90f, 0f, 0f) * model.transform.localRotation;
            b = CalcLocalBounds(model);
            size = b.size;
        }

        // Sideways (length along X)
        if (size.x > size.z * 1.3f && size.x > 1.5f)
        {
            model.transform.localRotation = Quaternion.Euler(0f, 90f, 0f) * model.transform.localRotation;
            b = CalcLocalBounds(model);
            size = b.size;
        }

        // If after rotations it's lying on its side (very flat on Z/X but tall on Y is small) - unlikely.
        // Another case: length ended up on Z but model is facing backwards; we can't know reliably.

        // 3) Fix absurdly huge models
        float maxDim2 = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
        if (maxDim2 > 25f)
        {
            float scale = 12f / maxDim2;
            model.transform.localScale = model.transform.localScale * scale;
            b = CalcLocalBounds(model);
            size = b.size;
        }

        // 3b) If proportions are nonsense (nearly cube / too tall), normalize to car-like proportions.
        // This catches broken imports like Ford Raptor where mesh data is collapsed.
        size = b.size;
        float len = Mathf.Max(size.x, size.z);
        if (len > 0.1f)
        {
            float heightRatio = size.y / len;
            float widthRatio = Mathf.Min(size.x, size.z) / len;
            if (heightRatio > 0.85f || widthRatio > 0.85f || (heightRatio > 0.6f && widthRatio > 0.6f))
            {
                string n = (entry != null && !string.IsNullOrEmpty(entry.displayName)) ? entry.displayName.ToLowerInvariant() : "";
                float targetLen = 5.0f;
                float targetW = 2.0f;
                float targetH = 1.7f;
                if (n.Contains("bus")) { targetLen = 12f; targetW = 2.6f; targetH = 3.1f; }
                else if (n.Contains("truck")) { targetLen = 7.5f; targetW = 2.4f; targetH = 2.8f; }
                else if (n.Contains("van") || n.Contains("hiace")) { targetLen = 4.8f; targetW = 1.9f; targetH = 2.0f; }
                else if (n.Contains("pickup") || n.Contains("raptor") || n.Contains("f-150") || n.Contains("ford")) { targetLen = 5.8f; targetW = 2.1f; targetH = 1.9f; }

                // Model is already oriented with length on Z after step 2.
                Vector3 s = model.transform.localScale;
                float sx = targetW / Mathf.Max(0.01f, size.x);
                float sy = targetH / Mathf.Max(0.01f, size.y);
                float sz = targetLen / Mathf.Max(0.01f, (size.z >= size.x ? size.z : size.x));
                // if somehow still X-long, handle
                if (size.x > size.z)
                {
                    sx = targetLen / Mathf.Max(0.01f, size.x);
                    sz = targetW / Mathf.Max(0.01f, size.z);
                }
                model.transform.localScale = new Vector3(s.x * sx, s.y * sy, s.z * sz);
                b = CalcLocalBounds(model);
            }
        }

        // 4) Ground and center X/Z
        b = CalcLocalBounds(model);
        if (b.size.sqrMagnitude < 0.0001f) return;
        Vector3 localPos = model.transform.localPosition;
        float lift = -b.min.y;
        float shiftX = -b.center.x;
        float shiftZ = -b.center.z;
        model.transform.localPosition = localPos + new Vector3(shiftX, lift, shiftZ);
    }

    Bounds CalcLocalBounds(GameObject model)
    {
        var renderers = model.GetComponentsInChildren<Renderer>(true);
        bool any = false;
        Bounds wb = new Bounds();
        for (int i = 0; i < renderers.Length; i++)
        {
            var r = renderers[i];
            if (r == null || r is ParticleSystemRenderer) continue;
            // skip inactive editor-only? no, include active
            if (!any) { wb = r.bounds; any = true; }
            else wb.Encapsulate(r.bounds);
        }
        if (!any) return new Bounds();

        // Convert world bounds to parent-local (modelRoot local) space
        Transform refT = model.transform.parent != null ? model.transform.parent : model.transform;
        Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        Vector3 c = wb.center; Vector3 e = wb.extents;
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3(
                c.x + ((i & 1) == 0 ? -e.x : e.x),
                c.y + ((i & 2) == 0 ? -e.y : e.y),
                c.z + ((i & 4) == 0 ? -e.z : e.z));
            Vector3 local = refT.InverseTransformPoint(corner);
            min = Vector3.Min(min, local);
            max = Vector3.Max(max, local);
        }
        return new Bounds((min + max) * 0.5f, max - min);
    }

    void Recolor()
    {
        if (currentModel == null) return;

        var renderers = currentModel.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            var r = renderers[i];
            if (r == null) continue;

            Material[] mats = r.materials; // creates per-instance copies
            for (int m = 0; m < mats.Length; m++)
            {
                Material mat = mats[m];
                if (mat == null || !CanColor(mat)) continue;

                float alpha = 1f;
                if (mat.HasProperty("_BaseColor")) alpha = mat.GetColor("_BaseColor").a;
                else if (mat.HasProperty("_Color")) alpha = mat.GetColor("_Color").a;

                var c = color;
                c.a = alpha;

                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
            }
            r.materials = mats;
        }

        PlayerPrefs.SetString(PrefColor, ColorUtility.ToHtmlStringRGBA(color));
    }

    static bool CanColor(Material mat)
    {
        string n = mat.name.ToLowerInvariant();
        if (n.Contains("glass") || n.Contains("window") || n.Contains("windshield")) return false;
        if (n.Contains("tire") || n.Contains("tyre") || n.Contains("wheel") || n.Contains("rubber")) return false;
        if (n.Contains("light") || n.Contains("lamp") || n.Contains("emissive")) return false;
        return true;
    }
}
