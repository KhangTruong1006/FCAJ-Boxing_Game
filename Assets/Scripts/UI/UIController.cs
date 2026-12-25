using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UIController : MonoBehaviour
{
    [SerializeField] public Slider healthSlider1, staminaSlider1;
    [SerializeField] public Slider healthSlider2, staminaSlider2;
    [SerializeField] public GameObject resultPanel;
    [SerializeField] private GameManager gameManager;
    [SerializeField] private TextMeshProUGUI timerText, resultText;
    [SerializeField] private TextMeshProUGUI usernameText1, usernameText2;

    private void Awake()
    {
        // Player 1 Stats - Health & Stamina
        if (healthSlider1 != null) 
        { 
            displaySliderValueUponStart(healthSlider1, 100f); 
        }
        if (staminaSlider1 != null)
        {
            displaySliderValueUponStart(staminaSlider1, 100f);
        }

        // Player 2 Stats - Health & Stamina
        if (healthSlider2 != null) 
        { 
            displaySliderValueUponStart(healthSlider2, 100f); 
        }
        if (staminaSlider2 != null)
        { 
            displaySliderValueUponStart(staminaSlider2, 100f); 
        }

    }

    private void displaySliderValueUponStart(Slider slider, float stat)
    {
        setSliderMaxValue(slider, stat);
        fillSliderBasedOnValue(slider, stat);
    }

    private void setSliderMaxValue(Slider slider, float maxValue)
    {
        slider.maxValue = maxValue;
    }

    public void fillSliderBasedOnValue(Slider slider, float value)
    {
        slider.value = value;
    }

    public void displayTimer(float time)
    {
        int minutes = Mathf.FloorToInt(time / 60);
        int seconds = Mathf.FloorToInt(time % 60);

        timerText.text = string.Format("{0:00} : {1:00}", minutes, seconds);
    }

    public void displayResult(string message)
    {
        if (resultText != null) {
            resultText.text = message;
            resultPanel.SetActive(true);
        }
    }
    public void displayWaitingForPlayers()
    {
        if (timerText != null)
        {
            timerText.text = "Waitings...";
        }
    }

    public void displayUsername(int slot, string username)
    {
        TextMeshProUGUI target = null;

        if (slot == 0)
        {
            target = usernameText1;
        }

        else if (slot == 1)
        {
            target = usernameText2;
        }

        if (target == null)
        {
            return;
        }

        target.richText = false;
        target.text = string.IsNullOrWhiteSpace(username)? $"Player {slot + 1}" : username;
    }
}
