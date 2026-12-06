using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider2D))]
public sealed class SettingsPopupButton : MonoBehaviour
{
    [SerializeField] private GameObject settingsPopup;
    [SerializeField] private bool showPopup = true;

    private void OnMouseDown()
    {
        if (showPopup) DemoMode.GearClicked();   // ★1205 連點齒輪五下開／關展示模式
        SetPopupVisible(showPopup);
    }

    public void SetPopupVisible(bool isVisible)
    {
        if (settingsPopup != null)
        {
            settingsPopup.SetActive(isVisible);
        }
    }
}
