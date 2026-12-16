using UnityEngine;

/// <summary>
/// Ajusta suavemente a velocidade percebida da música conforme a pressão da partida.
/// Usa a quantidade de inimigos vivos e a ocorrência de eventos caóticos.
/// Unity 2022.3 / Input Manager antigo: não depende do sistema de input.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public sealed class CrocauDynamicMusic : MonoBehaviour
{
    [Header("Audio")]
    [SerializeField] private AudioSource musicSource;
    [SerializeField, Min(0.1f)] private float calmPitch = 0.90f;
    [SerializeField, Min(0.1f)] private float chaosPitch = 1.18f;
    [SerializeField, Min(0.01f)] private float transitionSpeed = 0.22f;

    [Header("Chaos calculation")]
    [SerializeField] private EnemySpawnSystem enemySpawner;
    [SerializeField] private ChaosEventManager chaosEvents;
    [SerializeField, Range(0f, 1f)] private float eventChaosBonus = 0.30f;
    [SerializeField, Range(0f, 1f)] private float minimumChaos = 0f;
    [SerializeField, Range(0f, 1f)] private float manualChaos;

    [Header("Optional intensity override")]
    [Tooltip("Se ativado, usa somente Manual Chaos (0 a 1), ignorando a contagem de inimigos/eventos.")]
    [SerializeField] private bool useManualChaosOnly;

    private float currentPitch;
    private float targetPitch;

    /// <summary>Permite que outros sistemas definam uma pressão extra entre 0 e 1.</summary>
    public void SetManualChaos(float value)
    {
        manualChaos = Mathf.Clamp01(value);
    }

    private void Awake()
    {
        if (musicSource == null)
            musicSource = GetComponent<AudioSource>();

        if (enemySpawner == null)
            enemySpawner = EnemySpawnSystem.Instance;

        currentPitch = musicSource != null ? musicSource.pitch : calmPitch;
        targetPitch = currentPitch;
    }

    private void Update()
    {
        if (musicSource == null || !musicSource.isPlaying)
            return;

        float chaos = useManualChaosOnly ? manualChaos : CalculateChaos();
        chaos = Mathf.Clamp01(Mathf.Max(chaos, minimumChaos));

        targetPitch = Mathf.Lerp(calmPitch, chaosPitch, chaos);
        currentPitch = Mathf.MoveTowards(currentPitch, targetPitch, transitionSpeed * Time.unscaledDeltaTime);
        musicSource.pitch = currentPitch;
    }

    private float CalculateChaos()
    {
        float enemyPressure = 0f;
        if (enemySpawner != null)
        {
            int cap = Mathf.Max(1, enemySpawner.MaximumAliveEnemies);
            enemyPressure = Mathf.Clamp01((float)enemySpawner.AliveEnemyCount / cap);
        }

        float eventPressure = 0f;
        if (chaosEvents != null && chaosEvents.IsEventActive)
            eventPressure = eventChaosBonus;

        // A pressão dos inimigos domina; eventos acrescentam intensidade sem saturar sempre em 1.
        float combined = 1f - ((1f - enemyPressure) * (1f - eventPressure));
        return Mathf.Clamp01(Mathf.Max(combined, manualChaos));
    }

    private void OnValidate()
    {
        calmPitch = Mathf.Max(0.1f, calmPitch);
        chaosPitch = Mathf.Max(calmPitch, chaosPitch);
        transitionSpeed = Mathf.Max(0.01f, transitionSpeed);
    }
}
