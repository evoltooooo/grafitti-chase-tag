using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

#if UNITY_EDITOR
using UnityEditor;
#endif

[RequireComponent(typeof(Button))]
public class UIButtonCursorHover : MonoBehaviour,
    IPointerEnterHandler,
    IPointerExitHandler
{
    [Header("Hover Cursor")]
    [SerializeField] private Texture2D hoverCursor;

    [SerializeField] private Vector2 hotspot = Vector2.zero;

    private Button button;

    private void Awake()
    {
        button = GetComponent<Button>();
    }

    private void Reset()
    {
        AssignDefaultHoverCursor();
    }

    private void OnValidate()
    {
        if (hoverCursor == null)
        {
            AssignDefaultHoverCursor();
        }
    }

    private void AssignDefaultHoverCursor()
    {
#if UNITY_EDITOR
        if (hoverCursor != null)
            return;

        string[] results = AssetDatabase.FindAssets(
            "Kursor_Click t:Texture2D",
            new[] { "Assets/2D/UI/Cursors" }
        );

        if (results.Length == 0)
            return;

        string assetPath = AssetDatabase.GUIDToAssetPath(results[0]);

        hoverCursor = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);

        EditorUtility.SetDirty(this);
#endif
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (button == null || !button.IsInteractable())
            return;

        if (hoverCursor == null)
            return;

        if (Cursor.lockState == CursorLockMode.Locked)
            return;

        Cursor.SetCursor(
            hoverCursor,
            hotspot,
            CursorMode.Auto
        );
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        RestoreDefaultCursor();
    }

    private void RestoreDefaultCursor()
    {
        Cursor.SetCursor(
            null,
            Vector2.zero,
            CursorMode.Auto
        );
    }

    private void OnDisable()
    {
        RestoreDefaultCursor();
    }
}
