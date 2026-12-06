using UnityEngine;
using UnityEngine.UI;

// A place in the menus for your own art. Drop a sprite into the Image's Source Image and the
// slot switches from its placeholder look to your art; clear it and the placeholder comes back.
//
// While empty, the Image keeps its placeholder sprite and color, and the objects in
// showWhenEmpty are on (the "TITLE ART 900 x 200" label, or the fallback title text).
[ExecuteAlways]
[RequireComponent(typeof(Image))]
public class UIAssetSlot : MonoBehaviour
{
    [Tooltip("What goes here. Only a note for you; the placeholder label shows it too.")]
    public string slotName = "Art";
    [Tooltip("Size the art is laid out for, in reference pixels (1920 x 1080 canvas).")]
    public Vector2 recommendedSize = new Vector2(512f, 512f);

    [Header("Empty")]
    [Tooltip("Sprite that counts as 'no art yet' (the built-in rounded box). Leave it as is.")]
    public Sprite placeholderSprite;
    [Tooltip("Color while empty. Alpha 0 hides the box (e.g. a title whose fallback text is enough).")]
    public Color placeholderColor = new Color(1f, 1f, 1f, 0.1f);
    [Tooltip("Turned on while empty, off once art is assigned.")]
    public GameObject[] showWhenEmpty;

    [Header("With art")]
    [Tooltip("Tint for your art. White = as drawn.")]
    public Color artColor = Color.white;
    [Tooltip("Keep the art's proportions inside the slot.")]
    public bool preserveAspect = true;
    [Tooltip("Draw the art 9-sliced (frames, panels, buttons). Set the borders in the Sprite Editor.")]
    public bool nineSlice;

    private Image image;
    private Sprite appliedSprite;
    private bool applied;

    public Image Image => image != null ? image : image = GetComponent<Image>();
    public bool IsEmpty => Image.sprite == null || Image.sprite == placeholderSprite;

    void OnEnable()
    {
        applied = false;
        Apply();
    }

    void OnValidate()
    {
        applied = false;
        Apply();
    }

#if UNITY_EDITOR
    // Edit mode: follow sprite swaps in the Inspector right away.
    void Update()
    {
        if (!Application.isPlaying && (!applied || Image.sprite != appliedSprite))
            Apply();
    }
#endif

    public void Apply()
    {
        Image img = Image;
        if (img == null)
            return;

        bool empty = IsEmpty;
        if (empty)
        {
            if (img.sprite == null && placeholderSprite != null)
                img.sprite = placeholderSprite;
            img.color = placeholderColor;
            img.type = Image.Type.Sliced;
            img.preserveAspect = false;
        }
        else
        {
            img.color = artColor;
            img.type = nineSlice ? Image.Type.Sliced : Image.Type.Simple;
            img.preserveAspect = !nineSlice && preserveAspect;
        }

        if (showWhenEmpty != null)
            foreach (GameObject go in showWhenEmpty)
                if (go != null && go.activeSelf != empty)
                    go.SetActive(empty);

        appliedSprite = img.sprite;
        applied = true;
    }
}
