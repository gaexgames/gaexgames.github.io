using System;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Carteira persistente de sementes de cacau. Coloque em um objeto de UI e
/// atribua seedsCounterText no Inspector. A carteira continua entre partidas.
/// </summary>
[DisallowMultipleComponent]
public sealed class CocoaWallet : MonoBehaviour
{
    private const string PlayerPrefsKey = "Crocau_CocoaSeeds_v1";

    [Header("UI")]
    [SerializeField] private TMP_Text seedsCounterText;
    [SerializeField] private string counterPrefix = "Sementes: ";

    [Header("ÁUDIO OPCIONAL")]
    [SerializeField] private AudioSource pickupAudioSource;
    [SerializeField] private AudioClip pickupClip;

    [Header("PONTUAÇÃO")]
    [SerializeField, Min(0)] private int scorePerSeed = 25;
    [Tooltip("Opcional: conecte aqui o método do ScoreManager que soma pontos. Se houver listener persistente, ele será usado antes da integração automática.")]
    [SerializeField] private UnityEvent<int> onScoreAwarded = new UnityEvent<int>();

    private static CocoaWallet instance;
    private static int currentSeeds;
    private static bool walletLoaded;
    private static Type cachedScoreType;
    private static MethodInfo cachedScoreMethod;
    private static bool cachedScoreUsesFloat;

    private float lastPickupTime = -10f;
    private int pickupStreak;
    private static readonly object[] cachedScoreArguments = new object[1];

    public static CocoaWallet Instance => instance;

    public static int CurrentSeeds
    {
        get
        {
            EnsureWalletLoaded();
            return currentSeeds;
        }
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            enabled = false;
            return;
        }

        instance = this;
        EnsureWalletLoaded();
        RefreshCounter();
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }

    public static void Collect(int amount, int scoreOverride = -1)
    {
        if (amount <= 0) return;

        EnsureWalletLoaded();
        currentSeeds = Mathf.Max(0, currentSeeds + amount);
        PlayerPrefs.SetInt(PlayerPrefsKey, currentSeeds);
        PlayerPrefs.Save();

        if (instance != null)
        {
            instance.RefreshCounter();
            instance.PlayPickupFeedback();
        }

        int perSeed = scoreOverride >= 0
            ? scoreOverride
            : (instance != null ? instance.scorePerSeed : 25);
        int points = perSeed * amount;
        if (instance != null && instance.onScoreAwarded != null &&
            instance.onScoreAwarded.GetPersistentEventCount() > 0)
            instance.onScoreAwarded.Invoke(points);
        else
            AddScoreToManager(points);
    }

    public static void ResetWallet()
    {
        EnsureWalletLoaded();
        currentSeeds = 0;
        PlayerPrefs.SetInt(PlayerPrefsKey, 0);
        PlayerPrefs.Save();
        if (instance != null) instance.RefreshCounter();
    }

    private static void EnsureWalletLoaded()
    {
        if (walletLoaded) return;
        currentSeeds = Mathf.Max(0, PlayerPrefs.GetInt(PlayerPrefsKey, 0));
        walletLoaded = true;
    }

    private void RefreshCounter()
    {
        if (seedsCounterText != null)
            seedsCounterText.text = counterPrefix + currentSeeds.ToString();
    }

    private void PlayPickupFeedback()
    {
        if (pickupAudioSource == null || pickupClip == null)
            return;

        float now = Time.unscaledTime;
        pickupStreak = now - lastPickupTime <= 1.2f ? Mathf.Min(pickupStreak + 1, 12) : 1;
        lastPickupTime = now;

        float pitch = Mathf.Lerp(0.95f, 1.6f, Mathf.InverseLerp(1f, 8f, pickupStreak));
        pickupAudioSource.pitch = pitch;
        pickupAudioSource.PlayOneShot(pickupClip);
        pickupAudioSource.pitch = 1f;
    }

    private static void AddScoreToManager(int points)
    {
        object manager = ScoreManager.Instance;
        if (manager == null || points <= 0) return;

        Type targetType = manager.GetType();
        if (cachedScoreType != targetType)
        {
            cachedScoreType = targetType;
            cachedScoreMethod = null;
            cachedScoreUsesFloat = false;

            string[] methodNames = { "AddScore", "AddPoints", "AddBonusPoints" };
            for (int n = 0; n < methodNames.Length && cachedScoreMethod == null; n++)
            {
                cachedScoreMethod = targetType.GetMethod(methodNames[n], new[] { typeof(int) });
                if (cachedScoreMethod == null)
                {
                    cachedScoreMethod = targetType.GetMethod(methodNames[n], new[] { typeof(float) });
                    if (cachedScoreMethod != null)
                        cachedScoreUsesFloat = true;
                }
            }
        }

        if (cachedScoreMethod == null) return;
        cachedScoreArguments[0] = cachedScoreUsesFloat ? (object)(float)points : points;
        cachedScoreMethod.Invoke(manager, cachedScoreArguments);
    }
}
