using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Menu = MatchmakingStrings.Menu;
using State = MatchmakingClient.State;

// Plain helper, not a MonoBehaviour. No Inspector references are required.
internal sealed class MatchmakingMenuBindings
{
    private Button joinButton;
    private Button logoutButton;
    private Button cancelButton;
    private TextMeshProUGUI searchTimeText;
    
    private int shownSeconds = -1;

    public void Bind(MatchmakingClient client)
    {
        Unbind(client);

        joinButton = FindButton(Menu.JoinButton);
        logoutButton = FindButton(Menu.LogoutButton);
        cancelButton = FindButton(Menu.CancelButton);

        // Join remains connected through the existing JoinMenu.Join Inspector event.
        if (logoutButton != null) 
        { 
            logoutButton.onClick.AddListener(client.Logout); 
        }
        
        if (cancelButton != null)
        {
            cancelButton.onClick.AddListener(client.CancelSearch);
            searchTimeText = GetOrCreateSearchTimeText(cancelButton.transform);
        }
        
        shownSeconds = -1;
    }

    public void Unbind(MatchmakingClient client)
    {
        if (logoutButton != null) 
        { 
            logoutButton.onClick.RemoveListener(client.Logout); 
        }

        if (cancelButton != null) 
        { 
            cancelButton.onClick.RemoveListener(client.CancelSearch); 
        }

        joinButton = logoutButton = cancelButton = null;
        searchTimeText = null;
    }

    public void Refresh(State state, float searchStartedAt, bool isCancelling)
    {
        SetVisible(joinButton, state == State.Idle);
        SetVisible(logoutButton, state == State.Idle);
        SetVisible(cancelButton, state == State.Searching);

        if (cancelButton != null) 
        { 
            cancelButton.interactable = !isCancelling; 
        }

        if (state != State.Searching)
        {
            shownSeconds = -1;
            return;
        }

        if (searchTimeText == null)
        { 
            return; 
        }

        if (isCancelling)
        {
            searchTimeText.text = Menu.Cancelling;
            shownSeconds = -1;
            return;
        }

        int seconds = Mathf.FloorToInt(Time.realtimeSinceStartup - searchStartedAt);

        if (seconds == shownSeconds) 
        { 
            return; 
        }

        shownSeconds = seconds;
        searchTimeText.text = Menu.SearchTime(seconds);
    }

    private static Button FindButton(string objectName)
    {
        foreach (Button button in Object.FindObjectsByType<Button>(FindObjectsInactive.Include))
        { 
            if (button.name == objectName) 
            { 
                return button; 
            }
        }

        return null;
    }

    private static void SetVisible(Button button, bool visible)
    {
        if (button != null && button.gameObject.activeSelf != visible)
        { 
            button.gameObject.SetActive(visible); 
        }
    }

    private static TextMeshProUGUI GetOrCreateSearchTimeText(Transform parent)
    {
        Transform old = parent.Find(Menu.SearchTimeText);
        
        if (old != null) 
        { 
            return old.GetComponent<TextMeshProUGUI>(); 
        }

        // Read the existing label before creating a new TMP component.
        var buttonLabel = parent.GetComponentInChildren<TMP_Text>(true);
        var go = new GameObject(Menu.SearchTimeText, typeof(RectTransform));
       
        go.layer = parent.gameObject.layer;
        var rect = (RectTransform)go.transform;

        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -10f);
        rect.sizeDelta = new Vector2(500f, 40f);

        var text = go.AddComponent<TextMeshProUGUI>();

        if (buttonLabel != null) 
        { 
            text.font = buttonLabel.font; 
        }

        text.fontSize = 28f;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }
}
