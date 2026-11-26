using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class TimeSelector : MonoBehaviour
{
    public Button leftButton;
    public Button rightButton;
    public TextMeshProUGUI numberText;

    [SerializeField] private float[] availableHours = { 7f, 8f, 13f, 16.5f };
    public int currentIndex = 0;

    // A time that isn't in the list, set with SetTime() (e.g. the real time from ApiClient).
    private bool hasCustomTime;
    private float customTime;

    void Start()
    {
        if (hasCustomTime)
            Show(customTime); // SetTime() was called before this object became active
        else
            UpdateDisplay();

        leftButton.onClick.AddListener(PreviousNumber);
        rightButton.onClick.AddListener(NextNumber);
    }

    void PreviousNumber()
    {
        currentIndex--;
        if (currentIndex < 0)
            currentIndex = availableHours.Length - 1;
        UpdateDisplay();
    }

    void NextNumber()
    {
        currentIndex++;
        if (currentIndex >= availableHours.Length)
            currentIndex = 0;
        UpdateDisplay();
    }

    /// <summary>
    /// Select any hour, not only the ones in the list, e.g. 14.55 -> "14:33h".
    /// The arrows then continue from the closest hour in the list.
    /// </summary>
    public void SetTime(float hour)
    {
        currentIndex = ClosestIndex(hour);
        hasCustomTime = true;
        customTime = hour;
        Show(hour);
    }

    void UpdateDisplay()
    {
        hasCustomTime = false;
        Show(availableHours[currentIndex]);
    }

    void Show(float time)
    {
        Settings.SelectedTime = time;
        if (numberText == null) return;

        // Works for any value in the list, e.g. 16.5 -> "16:30h", 9.25 -> "09:15h"
        int hours = Mathf.FloorToInt(time);
        int minutes = Mathf.RoundToInt((time - hours) * 60f);
        if (minutes == 60) { hours++; minutes = 0; }
        numberText.text = hours.ToString("00") + ":" + minutes.ToString("00") + "h";
    }

    int ClosestIndex(float hour)
    {
        int best = 0;
        for (int i = 1; i < availableHours.Length; i++)
        {
            if (Mathf.Abs(availableHours[i] - hour) < Mathf.Abs(availableHours[best] - hour))
                best = i;
        }
        return best;
    }
}
