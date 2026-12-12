using System;
using System.Collections;
using UnityEngine;
using TMPro;

public class GuestStayTimer : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private TMP_Text timerText;
    [SerializeField] private bool showScreenTimer = false;

    private Coroutine timerCoroutine;
    private float remainingTime;
    private bool isRunning;
    private bool isCooldown;

    // Server deadline is the source of truth across app suspension / restart.
    private double endUnix = double.NaN;

    // Monotonic fallback used until ServerClock becomes available.
    private double localEndRealtime = double.NaN;

    public bool IsRunning => isRunning;
    public bool IsCooldown => isCooldown;

    public float RemainingTime
    {
        get
        {
            RefreshRemaining();
            return remainingTime;
        }
    }

    public event Action TimerFinished;
    public event Action CooldownFinished;

    private void Awake()
    {
        if (timerText != null)
            timerText.gameObject.SetActive(false);
    }

    private void OnEnable()
    {
        ServerClock.Synced += OnServerClockSynced;
    }

    private void OnDisable()
    {
        ServerClock.Synced -= OnServerClockSynced;
    }

    public void StartTimer(int guestCount)
    {
        float duration;

        if (guestCount <= 10)
            duration = 3 * 60f;
        else if (guestCount <= 15)
            duration = 5 * 60f;
        else
            duration = 7 * 60f;

        BeginCountdown(duration, false);
    }

    public void StartCooldown(float durationSeconds = 120f)
    {
        BeginCountdown(durationSeconds, true);
    }

    // Restore a stay using the remaining duration calculated by SaveManager.
    public void StartStay(float durationSeconds)
    {
        BeginCountdown(Mathf.Max(0f, durationSeconds), false);
    }

    private void BeginCountdown(float duration, bool cooldown)
    {
        if (timerText == null)
        {
            Debug.LogError("GuestStayTimer: Timer Text nie je priradený!");
            return;
        }

        if (timerCoroutine != null)
            StopCoroutine(timerCoroutine);

        remainingTime = Mathf.Max(0f, duration);
        isRunning = true;
        isCooldown = cooldown;

        endUnix = double.NaN;
        localEndRealtime = double.NaN;
        SetDeadlineFromAvailableClock();

        timerText.gameObject.SetActive(showScreenTimer);
        timerText.alignment = TextAlignmentOptions.Center;

        if (cooldown)
            GameTextView.Set(timerText, () => GameText.Get("next_wave_in", "02:00"));

        timerCoroutine = StartCoroutine(Countdown());
    }

    private void SetDeadlineFromAvailableClock()
    {
        if (ServerClock.IsSynced)
        {
            endUnix = ServerClock.NowUnix + remainingTime;
            localEndRealtime = double.NaN;
        }
        else
        {
            localEndRealtime = Time.realtimeSinceStartupAsDouble + remainingTime;
            endUnix = double.NaN;
        }
    }

    private void OnServerClockSynced()
    {
        if (!isRunning || !double.IsNaN(endUnix))
            return;

        // Preserve the time already elapsed on the local monotonic clock,
        // then switch to the trusted server deadline.
        RefreshRemaining();
        endUnix = ServerClock.NowUnix + remainingTime;
        localEndRealtime = double.NaN;
    }

    private void RefreshRemaining()
    {
        if (!isRunning)
            return;

        if (!double.IsNaN(endUnix) && ServerClock.IsSynced)
        {
            remainingTime = Mathf.Max(0f, (float)(endUnix - ServerClock.NowUnix));
        }
        else if (!double.IsNaN(localEndRealtime))
        {
            remainingTime = Mathf.Max(
                0f,
                (float)(localEndRealtime - Time.realtimeSinceStartupAsDouble));
        }
    }

    private IEnumerator Countdown()
    {
        int shownSeconds = -1;

        while (isRunning)
        {
            RefreshRemaining();

            if (remainingTime <= 0f)
                break;

            int seconds = Mathf.CeilToInt(remainingTime);
            if (seconds != shownSeconds)
            {
                shownSeconds = seconds;
                UpdateTimerDisplay(isCooldown);
            }

            yield return null;
        }

        if (!isRunning)
            yield break;

        remainingTime = 0f;
        UpdateTimerDisplay(isCooldown);

        isRunning = false;
        timerCoroutine = null;
        endUnix = double.NaN;
        localEndRealtime = double.NaN;

        if (isCooldown)
        {
            Debug.Log("Cooldown do ďalšej vlny sa skončil.");
            CooldownFinished?.Invoke();
        }
        else
        {
            Debug.Log("Guest stay time has ended!");
            TimerFinished?.Invoke();
        }
    }

    public void HideTimer()
    {
        if (timerCoroutine != null)
        {
            StopCoroutine(timerCoroutine);
            timerCoroutine = null;
        }

        isRunning = false;
        remainingTime = 0f;
        endUnix = double.NaN;
        localEndRealtime = double.NaN;

        if (timerText != null)
            timerText.gameObject.SetActive(false);
    }

    private void UpdateTimerDisplay(bool cooldown)
    {
        if (timerText == null)
            return;

        int total = Mathf.CeilToInt(remainingTime);
        int minutes = total / 60;
        int seconds = total % 60;

        string time = $"{minutes:00}:{seconds:00}";

        if (cooldown)
            GameTextView.Set(timerText, () => GameText.Get("next_wave_in", time));
        else
            GameTextView.Set(timerText, () => time);
    }
}
