using UnityEngine;
using UnityEngine.UI;

// The inside of the mask as the player sees it: a cat-face sack with two eye holes.
// It follows PlayerMask.WearProgress, so the sack is in place exactly when the disguise starts to work.
// The sack itself is drawn by the MaskSack material; edit that to change how it looks.
public class MaskFilter : MonoBehaviour
{
    [SerializeField] private PlayerMask playerMask;
    [Tooltip("Material using the UI/MaskSack shader. Eye size, cloth colour, stitches and texture are set there.")]
    [SerializeField] private Material sackMaterial;
    [Tooltip("Canvas order. Below 0 keeps the sack behind the HUD and the menus.")]
    [SerializeField] private int sortingOrder = -10;

    [Header("Cloth movement (fractions of the screen height)")]
    [Tooltip("How far the sack lags behind when looking around, per degree per second.")]
    [SerializeField] private float lookLag = 0.0002f;
    [Tooltip("How far the sack bounces with the camera's steps, jumps and landings, per metre of camera movement.")]
    [SerializeField] private float stepBounce = 0.35f;
    [Tooltip("The most the sack can drift from its resting place.")]
    [SerializeField] private float maxSway = 0.035f;
    [SerializeField] private float swaySmoothTime = 0.09f;
    [Tooltip("Downward push when the sack lands on the head. It springs back from this.")]
    [SerializeField] private float settleKick = 0.7f;
    [SerializeField] private float settleStiffness = 220f;
    [SerializeField] private float settleDamping = 14f;
    [Tooltip("How much the eye holes open and close with each breath.")]
    [SerializeField] private float breathAmount = 0.012f;
    [SerializeField] private float breathsPerSecond = 0.35f;

    static readonly int WearId = Shader.PropertyToID("_MaskSackWear");
    static readonly int SwayId = Shader.PropertyToID("_MaskSackSway");
    static readonly int ViewId = Shader.PropertyToID("_MaskSackView");

    private Camera playerCamera;
    private Canvas canvas;
    private bool wasMasked;
    private Quaternion lastRotation;
    private float restHeight;
    private Vector2 sway;
    private Vector2 swayVelocity;
    private float settle;
    private float settleVelocity;

    void Start()
    {
        if (playerMask == null)
            playerMask = GetComponent<PlayerMask>();

        PlayerController controller = GetComponent<PlayerController>();
        playerCamera = controller != null && controller.playerCamera != null
            ? controller.playerCamera
            : GetComponentInChildren<Camera>(true);

        if (playerMask == null || playerCamera == null || sackMaterial == null)
        {
            Debug.LogWarning("[MaskFilter] Needs a PlayerMask, a camera and a sack material; the mask will have no filter.", this);
            enabled = false;
            return;
        }

        BuildCanvas();
        ResetMotion();
    }

    void OnDisable()
    {
        if (canvas != null)
            canvas.enabled = false;
    }

    void OnDestroy()
    {
        if (canvas != null)
            Destroy(canvas.gameObject);
    }

    // After the player and camera have moved this frame.
    void LateUpdate()
    {
        float progress = playerMask.WearProgress;
        // The debug free camera switches the player camera off: that view is not from inside the sack.
        bool visible = progress > 0f && playerCamera.isActiveAndEnabled;

        if (visible != canvas.enabled)
        {
            canvas.enabled = visible;
            if (visible)
                ResetMotion();
        }

        if (!visible)
        {
            wasMasked = playerMask.IsMasked;
            return;
        }

        UpdateMotion(Time.deltaTime);

        float breath = Mathf.Sin(Time.time * breathsPerSecond * 2f * Mathf.PI) * breathAmount * progress;
        // Comes down fast, then slows as it is pulled into place; the other way round when it comes off.
        Shader.SetGlobalFloat(WearId, 1f - Mathf.Pow(1f - progress, 1.6f));
        Shader.SetGlobalVector(SwayId, new Vector4(sway.x, sway.y + settle, 0f, 0f));
        Shader.SetGlobalVector(ViewId, new Vector4((float)Screen.width / Mathf.Max(1, Screen.height), breath, 0f, 0f));
    }

    private void UpdateMotion(float dt)
    {
        // Paused: hold still.
        if (dt <= 0f)
            return;

        // The cloth trails behind the head: it drifts against the turn, and against the step.
        Quaternion rotation = playerCamera.transform.rotation;
        Vector3 turn = (Quaternion.Inverse(lastRotation) * rotation).eulerAngles;
        lastRotation = rotation;
        float yawSpeed = Mathf.DeltaAngle(0f, turn.y) / dt;
        float pitchSpeed = Mathf.DeltaAngle(0f, turn.x) / dt;

        float height = playerCamera.transform.localPosition.y;
        restHeight = Mathf.Lerp(restHeight, height, 1f - Mathf.Exp(-4f * dt));

        Vector2 target = new Vector2(-yawSpeed * lookLag, pitchSpeed * lookLag - (height - restHeight) * stepBounce);
        target = Vector2.ClampMagnitude(target, maxSway);
        sway = Vector2.SmoothDamp(sway, target, ref swayVelocity, swaySmoothTime, Mathf.Infinity, dt);

        if (playerMask.IsMasked && !wasMasked)
            settleVelocity -= settleKick;
        wasMasked = playerMask.IsMasked;

        // Small fixed steps keep the spring stable on slow frames.
        for (float left = Mathf.Min(dt, 0.1f); left > 0f; left -= 0.01f)
        {
            float step = Mathf.Min(left, 0.01f);
            settleVelocity += (-settle * settleStiffness - settleVelocity * settleDamping) * step;
            settle += settleVelocity * step;
        }
    }

    private void ResetMotion()
    {
        lastRotation = playerCamera.transform.rotation;
        restHeight = playerCamera.transform.localPosition.y;
        sway = swayVelocity = Vector2.zero;
        settle = settleVelocity = 0f;
    }

    private void BuildCanvas()
    {
        GameObject root = new GameObject("Mask Filter", typeof(Canvas));
        canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        canvas.enabled = false;

        GameObject sack = new GameObject("Sack", typeof(RawImage));
        sack.transform.SetParent(root.transform, false);
        RawImage image = sack.GetComponent<RawImage>();
        image.material = sackMaterial;
        image.raycastTarget = false;
        RectTransform rect = image.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
}
