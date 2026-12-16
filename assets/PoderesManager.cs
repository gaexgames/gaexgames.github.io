using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Events;
using Random = UnityEngine.Random;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Sistema procedural de poderes do Crocau.
/// A cada intervalo, sorteia 3 cartas viradas para baixo. O jogador escolhe uma;
/// a carta vira, revela suas vantagens/desvantagens e aplica os modificadores.
/// TAB abre/fecha a lista de poderes adquiridos.
/// </summary>
[DisallowMultipleComponent]
public sealed class PoderesManager : MonoBehaviour
{
    private enum PowerStat
    {
        Damage,
        FireRate,
        MoveSpeed,
        MaximumCR,
        Projectile,
        Pierce,
        Lifesteal,
        KillExplosion,
        HeatAura,
        Recoil,
        CRDrain,
        CritChance,
        CritDamage,
        WeaponRange,
        DamageResistance,
        LifestealOnHit,
        Roulette
    }

    [Serializable]
    private sealed class PowerCardUI
    {
        [Header("Componentes da carta")]
        public Button selectButton;
        [Tooltip("Transform que fará a animação de virar. Se vazio, usa o RectTransform do botão.")]
        public RectTransform flipTarget;
        [Tooltip("Face da frente com título, vantagem e desvantagem. Opcional se os textos estiverem fora dela.")]
        public GameObject frontFace;
        [Tooltip("Face de trás da carta, exibida antes da escolha.")]
        public GameObject backFace;
        public TMP_Text titleText;
        public TMP_Text advantageText;
        public TMP_Text disadvantageText;
    }

    private struct GeneratedPower
    {
        public string title;
        public PowerStat advantageStat;
        public float advantagePercent;
        public PowerStat disadvantageStat;
        public float disadvantagePercent;
        public string advantageDescription;
        public string disadvantageDescription;
        public bool isRoulette;
        public bool roulettePositive;
        public string rarity;
    }

    [Header("JOGADOR")]
    [SerializeField] private Transform playerRoot;
    [SerializeField] private string playerTag = "Player";
    [SerializeField] private CRManager playerCR;
    [SerializeField] private PlayerController playerController;
    [Tooltip("Deixe vazio para encontrar automaticamente todas as GunBase nos filhos do jogador.")]
    [SerializeField] private GunBase[] playerGuns;

    [Header("TEMPO ENTRE ESCOLHAS")]
    [Min(1f)]
    [SerializeField] private float intervalSeconds = 45f;
    [SerializeField, Min(1f)] private float firstChoiceSeconds = 20f;
    [SerializeField, Min(1)] private int firstChoiceKillRequirement = 25;
    [SerializeField, Min(1f)] private float secondChoiceSeconds = 45f;
    [SerializeField] private bool enableKeyboardSelection = true;
    [Tooltip("Tempo da animação de virar a carta. Usa tempo não escalado porque o jogo fica pausado.")]
    [Min(0.05f)]
    [SerializeField] private float flipDuration = 0.38f;
    [Tooltip("Quanto tempo a carta revelada fica visível antes de retomar o jogo.")]
    [Min(0f)]
    [SerializeField] private float revealHoldSeconds = 1.15f;

    [Header("FORÇA DOS PODERES")]
    [Range(0.01f, 1f)]
    [SerializeField] private float minimumAdvantagePercent = 0.10f;
    [Range(0.01f, 1f)]
    [SerializeField] private float maximumAdvantagePercent = 0.30f;
    [Range(0.01f, 1f)]
    [SerializeField] private float minimumDisadvantagePercent = 0.08f;
    [Range(0.01f, 1f)]
    [SerializeField] private float maximumDisadvantagePercent = 0.20f;

    [Header("UI — TRÊS CARTAS")]
    [SerializeField] private GameObject selectionPanel;
    [SerializeField] private PowerCardUI[] cards =
    {
        new PowerCardUI(), new PowerCardUI(), new PowerCardUI()
    };

    [Header("MUTAÇÕES — EFEITOS OPCIONAIS")]
    [SerializeField] private GameObject killExplosionPrefab;
    [SerializeField] private GameObject heatAuraPrefab;
    [SerializeField] private bool useDefaultEffects = true;
    [SerializeField, Min(0.1f)] private float killExplosionRadius = 1.8f;
    [SerializeField, Min(0.1f)] private float heatAuraRadius = 1.65f;
    [SerializeField, Min(0f)] private float heatAuraDamage = 4f;
    [SerializeField, Min(0.1f)] private float heatAuraTick = 0.45f;

    [Header("UI — PODERES ATIVOS (TAB)")]
    [SerializeField] private GameObject activePowersPanel;
    [SerializeField] private TMP_Text activePowersText;
    [Tooltip("Opcional: botão para fechar o painel de poderes ativos.")]
    [SerializeField] private Button closeActivePowersButton;

    [Header("DEBUG")]
    [SerializeField] private bool showDebugMessages;

    private static readonly string[] titleAdjectives =
    {
        "Amargo", "Açucarado", "Fervente", "Crocante", "Instável", "Selvagem",
        "Dourado", "Derretido", "Tostado", "Explosivo", "Misterioso", "Sombrio",
        "Radioativo", "Grudento", "Supremo", "Frenético", "Cósmico", "Perverso",
        "Elétrico", "Cristalizado", "Abissal", "Voraz", "Caótico", "Enigmático"
    };

    private static readonly string[] titleNouns =
    {
        "Impacto", "Instinto", "Essência", "Caos", "Fúria", "Êxtase", "Pacto",
        "Surto", "Ritual", "Motor", "Desejo", "Colapso", "Segredo", "Delírio",
        "Experimento", "Destino", "Metabolismo", "Reação", "Apocalipse", "Combustão",
        "Mutação", "Vórtice", "Decreto", "Sobrecarga"
    };

    private readonly List<PowerStat> availableStats = new List<PowerStat>(20);
    private readonly List<PowerStat> disadvantageStats = new List<PowerStat>(22);
    private readonly GeneratedPower[] generatedPowers = new GeneratedPower[3];
    private readonly int[] generatedPairKeys = new int[3];
    private readonly CanvasGroup[] cardCanvasGroups = new CanvasGroup[3];
    private readonly Collider2D[] mutationOverlapBuffer = new Collider2D[96];
    private readonly CRManager[] mutationDamagedBuffer = new CRManager[96];
    private int mutationDamagedCount;
    private readonly string[] generatedTitles = new string[3];
    private readonly Vector3[] originalCardScales = new Vector3[3];
    private readonly UnityAction[] buttonActions = new UnityAction[3];
    private readonly List<GeneratedPower> activePowers = new List<GeneratedPower>(256);
    private readonly StringBuilder activePowersBuilder = new StringBuilder(512);

    private float secondsUntilNextChoice;
    private float previousTimeScale = 1f;
    private bool isChoosing;
    private bool isRevealing;
    private bool isViewingActivePowers;
    private bool pauseOwnedByThisManager;
    private bool initialized;
    private int choiceCount;
    private float nextChoiceAt;
    private float heatAuraNextTick;
    private float crDrainAccumulator;
    private bool resolvingKillExplosion;

    // Multiplicadores acumulados. A aplicação é separada da Barra da Essência.
    private float damagePowerMultiplier = 1f;
    private float fireRatePowerMultiplier = 1f;
    private float moveSpeedPowerMultiplier = 1f;
    private float maximumCRPowerMultiplier = 1f;
    private int extraProjectiles;
    private int extraPierce;
    private float critChanceBonus;
    private float lifestealPerKill;
    private float killExplosionChance;
    private float heatAuraStrength;
    private float recoilMultiplier = 1f;
    private float critDamageMultiplier = 1f;
    private float weaponRangeMultiplier = 1f;
    private float damageTakenMultiplier = 1f;
    private float lifestealOnHitRatio;
    private float crDrainPerSecond;

    public static PoderesManager Instance { get; private set; }

    public bool IsChoosing => isChoosing;
    public int SelectedPowerCount => activePowers.Count;
    public float SecondsUntilNextChoice => secondsUntilNextChoice;

    private void Awake()
    {
        Instance = this;
        ResolvePlayerReferences();
        BuildAvailableStats();
        CaptureCardScales();
        BindCardButtons();

        if (selectionPanel != null)
            selectionPanel.SetActive(false);
        if (activePowersPanel != null)
            activePowersPanel.SetActive(false);

        if (closeActivePowersButton != null)
            closeActivePowersButton.onClick.AddListener(CloseActivePowers);

        if (availableStats.Count < 2)
        {
            Debug.LogError(
                "PoderesManager: configure pelo menos dois atributos disponíveis. Confira Player Root, CRManager, PlayerController e GunBase.", this);
            enabled = false;
            return;
        }

        if (!HasCompleteCardUI())
        {
            Debug.LogError(
                "PoderesManager: configure o Selection Panel e as três cartas. Cada carta precisa de Button, Title, Advantage e Disadvantage.", this);
            enabled = false;
            return;
        }

        nextChoiceAt = firstChoiceSeconds;
        secondsUntilNextChoice = firstChoiceSeconds;
        PrewarmMutationEffects();
        RefreshActivePowersUI();
        initialized = true;
    }

    private void Update()
    {
        if (!initialized)
            return;

        if (isChoosing)
        {
            if (!isRevealing)
                ReadKeyboardSelection();
            return;
        }

        if (isViewingActivePowers)
        {
            if (Input.GetKeyDown(KeyCode.Tab))
                CloseActivePowers();
            return;
        }

        // Não abre telas nem acumula tempo enquanto o jogador está morto,
        // desativado (por exemplo, durante uma captura) ou em outro pause.
        if (playerCR != null && playerCR.IsDead)
            return;
        if (playerRoot != null && !playerRoot.gameObject.activeInHierarchy)
            return;
        if (Time.timeScale <= 0f)
            return;

        if (Input.GetKeyDown(KeyCode.Tab))
        {
            OpenActivePowers();
            return;
        }

        float survival = ScoreManager.Instance != null ? ScoreManager.Instance.SurvivalSeconds : Time.timeSinceLevelLoad;
        int kills = ScoreManager.Instance != null ? ScoreManager.Instance.CurrentKills : 0;
        if (choiceCount == 0)
        {
            secondsUntilNextChoice = Mathf.Max(0f, firstChoiceSeconds - survival);
            if (survival >= firstChoiceSeconds || kills >= firstChoiceKillRequirement)
                OpenPowerSelection();
        }
        else
        {
            secondsUntilNextChoice = Mathf.Max(0f, nextChoiceAt - survival);
            if (survival >= nextChoiceAt)
                OpenPowerSelection();
        }

        UpdateMutationEffects();
    }

    private void ResolvePlayerReferences()
    {
        if (playerRoot == null)
        {
            GameObject playerObject = null;
            try
            {
                if (!string.IsNullOrEmpty(playerTag))
                    playerObject = GameObject.FindGameObjectWithTag(playerTag);
            }
            catch (UnityException)
            {
                Debug.LogWarning("PoderesManager: a Tag configurada para o jogador não existe. Arraste Player Root no Inspector.", this);
            }

            if (playerObject != null)
                playerRoot = playerObject.transform;
        }

        if (playerRoot == null)
            return;

        if (playerCR == null)
        {
            playerCR = playerRoot.GetComponent<CRManager>();
            if (playerCR == null) playerCR = playerRoot.GetComponentInParent<CRManager>();
            if (playerCR == null) playerCR = playerRoot.GetComponentInChildren<CRManager>(true);
        }

        if (playerController == null)
        {
            playerController = playerRoot.GetComponent<PlayerController>();
            if (playerController == null) playerController = playerRoot.GetComponentInParent<PlayerController>();
            if (playerController == null) playerController = playerRoot.GetComponentInChildren<PlayerController>(true);
        }

        if (playerGuns == null || playerGuns.Length == 0)
            playerGuns = playerRoot.GetComponentsInChildren<GunBase>(true);
    }

    private void BuildAvailableStats()
    {
        availableStats.Clear();
        bool hasGun = HasAnyGun();

        if (hasGun)
        {
            availableStats.Add(PowerStat.Damage);
            availableStats.Add(PowerStat.FireRate);
            availableStats.Add(PowerStat.Projectile);
            availableStats.Add(PowerStat.Pierce);
        }
        if (playerController != null)
            availableStats.Add(PowerStat.MoveSpeed);
        if (hasGun)
        {
            availableStats.Add(PowerStat.CritChance);
            availableStats.Add(PowerStat.CritDamage);
            availableStats.Add(PowerStat.WeaponRange);
            availableStats.Add(PowerStat.LifestealOnHit);
        }
        if (playerCR != null)
        {
            availableStats.Add(PowerStat.MaximumCR);
            availableStats.Add(PowerStat.Lifesteal);
            availableStats.Add(PowerStat.KillExplosion);
            availableStats.Add(PowerStat.HeatAura);
            availableStats.Add(PowerStat.DamageResistance);
        }

        BuildDisadvantageStats();
    }

    private void BuildDisadvantageStats()
    {
        disadvantageStats.Clear();
        bool hasGun = HasAnyGun();
        if (hasGun)
        {
            disadvantageStats.Add(PowerStat.Damage);
            disadvantageStats.Add(PowerStat.FireRate);
            disadvantageStats.Add(PowerStat.Recoil);
            disadvantageStats.Add(PowerStat.CritChance);
            disadvantageStats.Add(PowerStat.CritDamage);
            disadvantageStats.Add(PowerStat.WeaponRange);
        }
        if (playerController != null)
            disadvantageStats.Add(PowerStat.MoveSpeed);
        if (playerCR != null)
        {
            disadvantageStats.Add(PowerStat.MaximumCR);
            disadvantageStats.Add(PowerStat.DamageResistance);
            disadvantageStats.Add(PowerStat.CRDrain);
        }

        // Só oferece penalidades mecânicas que realmente podem retirar algo já adquirido.
        if (extraProjectiles > 0) disadvantageStats.Add(PowerStat.Projectile);
        if (extraPierce > 0) disadvantageStats.Add(PowerStat.Pierce);
        if (lifestealPerKill > 0f) disadvantageStats.Add(PowerStat.Lifesteal);
        if (killExplosionChance > 0f) disadvantageStats.Add(PowerStat.KillExplosion);
        if (heatAuraStrength > 0f) disadvantageStats.Add(PowerStat.HeatAura);
        if (lifestealOnHitRatio > 0f) disadvantageStats.Add(PowerStat.LifestealOnHit);
    }

    private void PrewarmMutationEffects()
    {
        ObjectPoolManager pool = ObjectPoolManager.Instance;
        if (pool == null) return;
        if (killExplosionPrefab != null) pool.Prewarm(killExplosionPrefab, 8);
        if (heatAuraPrefab != null) pool.Prewarm(heatAuraPrefab, 4);
    }

    private bool HasAnyGun()
    {
        if (playerGuns == null)
            return false;

        for (int i = 0; i < playerGuns.Length; i++)
        {
            if (playerGuns[i] != null)
                return true;
        }
        return false;
    }

    private void CaptureCardScales()
    {
        for (int i = 0; i < 3; i++)
        {
            if (cards != null && i < cards.Length && cards[i] != null)
            {
                RectTransform target = GetFlipTarget(cards[i]);
                originalCardScales[i] = target != null ? target.localScale : Vector3.one;
                if (target != null)
                {
                    cardCanvasGroups[i] = target.GetComponent<CanvasGroup>();
                    if (cardCanvasGroups[i] == null) cardCanvasGroups[i] = target.gameObject.AddComponent<CanvasGroup>();
                }
            }
            else
            {
                originalCardScales[i] = Vector3.one;
            }
        }
    }

    private RectTransform GetFlipTarget(PowerCardUI card)
    {
        if (card == null)
            return null;
        if (card.flipTarget != null)
            return card.flipTarget;
        return card.selectButton != null ? card.selectButton.GetComponent<RectTransform>() : null;
    }

    private void BindCardButtons()
    {
        if (cards == null)
            return;

        int count = Mathf.Min(3, cards.Length);
        for (int i = 0; i < count; i++)
        {
            if (cards[i] == null || cards[i].selectButton == null)
                continue;

            int capturedIndex = i;
            UnityAction action = () => SelectPower(capturedIndex);
            buttonActions[i] = action;
            cards[i].selectButton.onClick.AddListener(action);
        }
    }

    private bool HasCompleteCardUI()
    {
        if (selectionPanel == null || cards == null || cards.Length < 3)
            return false;

        for (int i = 0; i < 3; i++)
        {
            PowerCardUI card = cards[i];
            if (card == null || card.selectButton == null || card.titleText == null ||
                card.advantageText == null || card.disadvantageText == null)
                return false;
        }
        return true;
    }

    private void OpenPowerSelection()
    {
        if (isChoosing || isViewingActivePowers || !HasCompleteCardUI())
            return;

        GenerateThreePowers();
        PrepareFaceDownCards();

        PauseGame();
        isChoosing = true;
        isRevealing = false;
        selectionPanel.SetActive(true);

        for (int i = 0; i < 3; i++)
            cards[i].selectButton.interactable = true;

        if (showDebugMessages)
            Debug.Log("Crocau: três cartas sorteadas e viradas para baixo. Escolha uma.", this);
    }

    private void PauseGame()
    {
        if (pauseOwnedByThisManager)
            return;

        previousTimeScale = Time.timeScale;
        if (previousTimeScale <= 0f)
            previousTimeScale = 1f;
        Time.timeScale = 0f;
        pauseOwnedByThisManager = true;
    }

    private void RestoreGameTime()
    {
        if (!pauseOwnedByThisManager)
            return;

        Time.timeScale = previousTimeScale > 0f ? previousTimeScale : 1f;
        pauseOwnedByThisManager = false;
    }

    private void GenerateThreePowers()
    {
        BuildDisadvantageStats();
        bool rouletteAlreadyGenerated = false;
        for (int i = 0; i < 3; i++)
        {
            int attempts = 0;
            bool accepted = false;
            while (!accepted && attempts < 16)
            {
                attempts++;
                string title = GenerateUniqueTitle(i);
                if (!rouletteAlreadyGenerated && Random.value < 0.075f)
                {
                    rouletteAlreadyGenerated = true;
                    bool positive = Random.value >= 0.5f;
                    generatedPowers[i] = new GeneratedPower
                    {
                        title = "Roleta " + title,
                        rarity = "ANOMALIA",
                        isRoulette = true,
                        roulettePositive = positive,
                        advantageDescription = positive ? "+55% em vários atributos e mutações" : "Roleta reversa: penalidades em atributos e mutações",
                        disadvantageDescription = positive ? "Sem penalidade — a sorte sorriu!" : "A roleta cobrou seu preço."
                    };
                    generatedPairKeys[i] = -100 - i;
                    accepted = !IsPairAlreadyUsed(generatedPairKeys[i], i);
                    continue;
                }

                PowerStat advantageStat = availableStats[Random.Range(0, availableStats.Count)];
                PowerStat disadvantageStat = disadvantageStats[Random.Range(0, disadvantageStats.Count)];
                int statAttempts = 0;
                while (disadvantageStat == advantageStat && statAttempts < 12)
                {
                    disadvantageStat = disadvantageStats[Random.Range(0, disadvantageStats.Count)];
                    statAttempts++;
                }

                float rarityRoll = Random.value;
                string rarity;
                float rarityScale;
                if (rarityRoll < 0.025f)
                {
                    rarity = "ANÔMALO";
                    rarityScale = 1.85f;
                }
                else if (rarityRoll < 0.11f)
                {
                    rarity = "MUTANTE";
                    rarityScale = 1.5f;
                }
                else if (rarityRoll < 0.31f)
                {
                    rarity = "RARO";
                    rarityScale = 1.22f;
                }
                else
                {
                    rarity = "COMUM";
                    rarityScale = 1f;
                }

                float advantagePercent = Mathf.Clamp(Random.Range(minimumAdvantagePercent, maximumAdvantagePercent) * rarityScale, 0.05f, 0.72f);
                float disadvantagePercent = Mathf.Clamp(Random.Range(minimumDisadvantagePercent, maximumDisadvantagePercent), 0.05f, 0.45f);
                int pairKey = ((int)advantageStat * 100) + (int)disadvantageStat;
                generatedPowers[i] = new GeneratedPower
                {
                    title = title,
                    rarity = rarity,
                    advantageStat = advantageStat,
                    advantagePercent = advantagePercent,
                    disadvantageStat = disadvantageStat,
                    disadvantagePercent = disadvantagePercent,
                    advantageDescription = BuildStatDescription(advantageStat, advantagePercent, true),
                    disadvantageDescription = BuildStatDescription(disadvantageStat, disadvantagePercent, false)
                };
                generatedPairKeys[i] = pairKey;
                accepted = !IsPairAlreadyUsed(pairKey, i);
            }

            if (!accepted)
            {
                generatedPairKeys[i] = 10000 + i;
                generatedPowers[i].title = generatedTitles[i];
            }
        }
    }

    private bool IsPairAlreadyUsed(int pairKey, int currentIndex)
    {
        for (int i = 0; i < currentIndex; i++)
        {
            if (generatedPairKeys[i] == pairKey)
                return true;
        }
        return false;
    }

    private string GenerateUniqueTitle(int currentIndex)
    {
        for (int attempt = 0; attempt < 32; attempt++)
        {
            string adjective = titleAdjectives[UnityEngine.Random.Range(0, titleAdjectives.Length)].Trim();
            string noun = titleNouns[UnityEngine.Random.Range(0, titleNouns.Length)];
            string candidate = adjective + " " + noun;

            bool alreadyUsed = false;
            for (int i = 0; i < currentIndex; i++)
            {
                if (generatedTitles[i] == candidate)
                {
                    alreadyUsed = true;
                    break;
                }
            }

            if (!alreadyUsed)
            {
                generatedTitles[currentIndex] = candidate;
                return candidate;
            }
        }

        string fallback = "Poder " + (currentIndex + 1);
        generatedTitles[currentIndex] = fallback;
        return fallback;
    }

    private string BuildStatDescription(PowerStat stat, float percent, bool isAdvantage)
    {
        int roundedPercent = Mathf.Max(1, Mathf.RoundToInt(percent * 100f));
        string sign = isAdvantage ? "+" : "-";
        switch (stat)
        {
            case PowerStat.Damage: return "Dano " + sign + roundedPercent + "%";
            case PowerStat.FireRate: return "Cadência " + sign + roundedPercent + "%";
            case PowerStat.MoveSpeed: return "Velocidade " + sign + roundedPercent + "%";
            case PowerStat.MaximumCR: return "CR máxima " + sign + roundedPercent + "%";
            case PowerStat.Projectile: return (isAdvantage ? "+1" : "-1") + " projétil em leque";
            case PowerStat.Pierce: return (isAdvantage ? "+1" : "-1") + " perfuração";
            case PowerStat.Lifesteal: return "Vampirismo por abate " + sign + Mathf.Max(1, Mathf.RoundToInt(roundedPercent * 0.2f)) + "% da CR máxima";
            case PowerStat.KillExplosion: return "Chance de explosão ao abater " + sign + roundedPercent + "%";
            case PowerStat.HeatAura: return "Força da aura amarga " + sign + roundedPercent + "%";
            case PowerStat.Recoil: return "Recuo físico " + (isAdvantage ? "-" : "+") + roundedPercent + "%";
            case PowerStat.CRDrain: return "Dreno fora de combate " + (isAdvantage ? "-" : "+") + (roundedPercent * 0.1f).ToString("0.#") + "% da CR máxima/s";
            case PowerStat.CritChance: return "Chance crítica " + sign + roundedPercent + "%";
            case PowerStat.CritDamage: return "Dano crítico " + sign + roundedPercent + "%";
            case PowerStat.WeaponRange: return "Alcance da arma " + sign + roundedPercent + "%";
            case PowerStat.DamageResistance: return "Dano recebido " + (isAdvantage ? "-" : "+") + roundedPercent + "%";
            case PowerStat.LifestealOnHit: return "Roubo de vida por acerto " + sign + roundedPercent + "%";
            default: return string.Empty;
        }
    }

    private void PrepareFaceDownCards()
    {
        for (int i = 0; i < 3; i++)
        {
            PowerCardUI ui = cards[i];
            RectTransform flipTarget = GetFlipTarget(ui);
            if (flipTarget != null)
                flipTarget.localScale = originalCardScales[i];

            if (ui.frontFace != null)
                ui.frontFace.SetActive(false);
            if (ui.backFace != null)
                ui.backFace.SetActive(true);

            // Fallback: se não houver objetos de frente/verso separados, os textos
            // ficam ocultos semanticamente até a carta ser virada.
            ui.titleText.text = "???";
            ui.advantageText.text = "Escolha esta carta";
            ui.disadvantageText.text = string.Empty;
            ui.selectButton.interactable = true;
            if (cardCanvasGroups[i] != null) cardCanvasGroups[i].alpha = 1f;
        }
    }

    private void SetCardFace(int index, bool reveal)
    {
        PowerCardUI ui = cards[index];
        if (ui.frontFace != null)
            ui.frontFace.SetActive(reveal);
        if (ui.backFace != null)
            ui.backFace.SetActive(!reveal);

        if (!reveal)
        {
            ui.titleText.text = "???";
            ui.advantageText.text = "Escolha esta carta";
            ui.disadvantageText.text = string.Empty;
            return;
        }

        GeneratedPower power = generatedPowers[index];
        ui.titleText.text = "<size=70%>" + power.rarity + "</size>\n" + power.title;
        ui.advantageText.text = "VANTAGEM\n" + power.advantageDescription;
        ui.disadvantageText.text = "DESVANTAGEM\n" + power.disadvantageDescription;
    }

    private void ReadKeyboardSelection()
    {
        if (!enableKeyboardSelection)
            return;

        if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1))
            SelectPower(0);
        else if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2))
            SelectPower(1);
        else if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3))
            SelectPower(2);
    }

    /// <summary>Chamado pelo botão da carta ou pelos atalhos 1, 2 e 3.</summary>
    public void SelectPower(int index)
    {
        if (!isChoosing || isRevealing || index < 0 || index >= 3)
            return;

        isRevealing = true;
        for (int i = 0; i < 3; i++)
            cards[i].selectButton.interactable = false;

        StartCoroutine(RevealAndApplyPower(index));
    }

    private IEnumerator RevealAndApplyPower(int index)
    {
        RectTransform target = GetFlipTarget(cards[index]);
        Vector3 baseScale = originalCardScales[index];
        float halfDuration = Mathf.Max(0.025f, flipDuration * 0.5f);
        float elapsed = 0f;

        // Primeira metade: fecha a carta no eixo X.
        while (elapsed < halfDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / halfDuration);
            if (target != null)
                target.localScale = new Vector3(baseScale.x * (1f - t), baseScale.y, baseScale.z);
            yield return null;
        }

        if (target != null)
            target.localScale = new Vector3(0f, baseScale.y, baseScale.z);

        // No ponto em que a carta fica de lado, revela o conteúdo e aplica os efeitos.
        SetCardFace(index, true);
        for (int cardIndex = 0; cardIndex < 3; cardIndex++)
        {
            if (cardIndex == index) continue;
            SetCardFace(cardIndex, true);
            if (cardCanvasGroups[cardIndex] != null) cardCanvasGroups[cardIndex].alpha = 0.28f;
        }
        GeneratedPower chosenPower = generatedPowers[index];
        ApplyPower(chosenPower);
        activePowers.Add(chosenPower);
        RefreshActivePowersUI();

        elapsed = 0f;
        while (elapsed < halfDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / halfDuration);
            if (target != null)
                target.localScale = new Vector3(baseScale.x * t, baseScale.y, baseScale.z);
            yield return null;
        }

        if (target != null)
            target.localScale = baseScale;

        float holdElapsed = 0f;
        while (holdElapsed < revealHoldSeconds)
        {
            holdElapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        FinishPowerSelection(chosenPower);
    }

    private void FinishPowerSelection(GeneratedPower chosenPower)
    {
        isChoosing = false;
        isRevealing = false;

        if (selectionPanel != null)
            selectionPanel.SetActive(false);

        RestoreGameTime();
        float survival = ScoreManager.Instance != null ? ScoreManager.Instance.SurvivalSeconds : Time.timeSinceLevelLoad;
        choiceCount++;
        nextChoiceAt = secondChoiceSeconds + Mathf.Max(0, choiceCount - 1) * intervalSeconds;
        secondsUntilNextChoice = Mathf.Max(0f, nextChoiceAt - survival);

        if (showDebugMessages)
            Debug.Log("Crocau: poder revelado e aplicado — " + chosenPower.title, this);
    }

    private void ApplyPower(GeneratedPower power)
    {
        if (power.isRoulette)
        {
            float rouletteMultiplier = power.roulettePositive ? 1.55f : 0.75f;
            damagePowerMultiplier = Mathf.Clamp(damagePowerMultiplier * rouletteMultiplier, 0.1f, 5f);
            fireRatePowerMultiplier = Mathf.Clamp(fireRatePowerMultiplier * rouletteMultiplier, 0.1f, 5f);
            moveSpeedPowerMultiplier = Mathf.Clamp(moveSpeedPowerMultiplier * rouletteMultiplier, 0.25f, 3f);
            maximumCRPowerMultiplier = Mathf.Clamp(maximumCRPowerMultiplier * rouletteMultiplier, 0.25f, 3f);
            if (power.roulettePositive)
            {
                extraProjectiles++;
                extraPierce++;
                critChanceBonus += 0.08f;
                lifestealPerKill += playerCR != null ? playerCR.MaximumCR * 0.04f : 4f;
                killExplosionChance += 0.12f;
                heatAuraStrength += 0.25f;
                critDamageMultiplier = Mathf.Clamp(critDamageMultiplier * 1.3f, 0.5f, 4f);
                weaponRangeMultiplier = Mathf.Clamp(weaponRangeMultiplier * 1.12f, 0.5f, 2.5f);
                damageTakenMultiplier = Mathf.Clamp(damageTakenMultiplier * 0.9f, 0.2f, 3f);
                lifestealOnHitRatio = Mathf.Clamp(lifestealOnHitRatio + 0.04f, 0f, 0.35f);
                recoilMultiplier = Mathf.Max(0.25f, recoilMultiplier * 0.75f);
            }
            else
            {
                extraProjectiles = Mathf.Max(0, Mathf.FloorToInt(extraProjectiles * 0.75f));
                extraPierce = Mathf.Max(0, Mathf.FloorToInt(extraPierce * 0.75f));
                critChanceBonus *= 0.75f;
                lifestealPerKill *= 0.75f;
                killExplosionChance *= 0.75f;
                heatAuraStrength *= 0.75f;
                critDamageMultiplier = Mathf.Clamp(critDamageMultiplier * 0.85f, 0.5f, 4f);
                weaponRangeMultiplier = Mathf.Clamp(weaponRangeMultiplier * 0.9f, 0.5f, 2.5f);
                damageTakenMultiplier = Mathf.Clamp(damageTakenMultiplier * 1.12f, 0.2f, 3f);
                lifestealOnHitRatio = Mathf.Max(0f, lifestealOnHitRatio - 0.025f);
                recoilMultiplier = Mathf.Min(3f, recoilMultiplier * 1.25f);
                if (playerCR != null)
                    crDrainPerSecond += playerCR.MaximumCR * 0.005f;
            }
        }
        else
        {
            ApplyPowerStat(power, power.advantageStat, 1f + power.advantagePercent, true);
            ApplyPowerStat(power, power.disadvantageStat, 1f - power.disadvantagePercent, false);
        }

        RefreshPowerModifiers();
    }

    private void ApplyPowerStat(GeneratedPower power, PowerStat stat, float multiplier, bool isAdvantage)
    {
        switch (stat)
        {
            case PowerStat.Damage:
                damagePowerMultiplier = Mathf.Clamp(damagePowerMultiplier * multiplier, 0.1f, 5f);
                break;
            case PowerStat.FireRate:
                fireRatePowerMultiplier = Mathf.Clamp(fireRatePowerMultiplier * multiplier, 0.1f, 5f);
                break;
            case PowerStat.MoveSpeed:
                moveSpeedPowerMultiplier = Mathf.Clamp(moveSpeedPowerMultiplier * multiplier, 0.25f, 3f);
                break;
            case PowerStat.MaximumCR:
                maximumCRPowerMultiplier = Mathf.Clamp(maximumCRPowerMultiplier * multiplier, 0.25f, 3f);
                break;
            case PowerStat.Projectile:
                extraProjectiles = Mathf.Clamp(extraProjectiles + (isAdvantage ? 1 : -1), 0, 8);
                break;
            case PowerStat.Pierce:
                extraPierce = Mathf.Clamp(extraPierce + (isAdvantage ? 1 : -1), 0, 12);
                break;
            case PowerStat.Lifesteal:
                if (playerCR != null)
                    lifestealPerKill = Mathf.Max(0f, lifestealPerKill + playerCR.MaximumCR * (isAdvantage ? power.advantagePercent : -power.disadvantagePercent) * 0.2f);
                break;
            case PowerStat.KillExplosion:
                killExplosionChance = Mathf.Clamp01(killExplosionChance + (isAdvantage ? power.advantagePercent : -power.disadvantagePercent));
                break;
            case PowerStat.HeatAura:
                heatAuraStrength = Mathf.Clamp(heatAuraStrength + (isAdvantage ? power.advantagePercent : -power.disadvantagePercent), 0f, 3f);
                break;
            case PowerStat.Recoil:
                recoilMultiplier = Mathf.Clamp(recoilMultiplier * (isAdvantage ? 1f / multiplier : 1f + (1f - multiplier)), 0.25f, 3f);
                break;
            case PowerStat.CRDrain:
                if (!isAdvantage && playerCR != null)
                    crDrainPerSecond += playerCR.MaximumCR * power.disadvantagePercent * 0.1f;
                else
                    crDrainPerSecond = Mathf.Max(0f, crDrainPerSecond - 0.12f);
                break;
            case PowerStat.CritChance:
                critChanceBonus = Mathf.Clamp(critChanceBonus + (isAdvantage ? power.advantagePercent : -power.disadvantagePercent), -0.5f, 0.75f);
                break;
            case PowerStat.CritDamage:
                critDamageMultiplier = Mathf.Clamp(critDamageMultiplier * multiplier, 0.5f, 4f);
                break;
            case PowerStat.WeaponRange:
                weaponRangeMultiplier = Mathf.Clamp(weaponRangeMultiplier * multiplier, 0.5f, 2.5f);
                break;
            case PowerStat.DamageResistance:
                damageTakenMultiplier = Mathf.Clamp(damageTakenMultiplier * (isAdvantage ? 1f - power.advantagePercent : 1f + power.disadvantagePercent), 0.2f, 3f);
                break;
            case PowerStat.LifestealOnHit:
                lifestealOnHitRatio = Mathf.Clamp(lifestealOnHitRatio + (isAdvantage ? power.advantagePercent : -power.disadvantagePercent), 0f, 0.35f);
                break;
        }
    }

    private void RefreshPowerModifiers()
    {
        if (playerGuns != null)
        {
            for (int i = 0; i < playerGuns.Length; i++)
            {
                GunBase gun = playerGuns[i];
                if (gun == null) continue;
                gun.SetPowerMultipliers(damagePowerMultiplier, fireRatePowerMultiplier);
                gun.SetPowerMutationModifiers(extraProjectiles, extraPierce, critChanceBonus);
                gun.SetPowerRecoilMultiplier(recoilMultiplier);
                gun.SetPowerCritDamageMultiplier(critDamageMultiplier);
                gun.SetPowerRangeMultiplier(weaponRangeMultiplier);
                gun.SetPowerLifestealOnHitRatio(lifestealOnHitRatio);
            }
        }

        if (playerController != null)
            playerController.SetPowerMoveSpeedMultiplier(moveSpeedPowerMultiplier);
        if (playerCR != null)
        {
            playerCR.SetPowerMaximumCRMultiplier(maximumCRPowerMultiplier);
            playerCR.SetPowerDamageTakenMultiplier(damageTakenMultiplier);
        }
    }

    /// <summary>Chamado pelo CRManager uma vez por inimigo abatido.</summary>
    public void RegisterEnemyKill(CRManager deadEnemy)
    {
        if (playerCR == null || playerCR.IsDead) return;
        if (lifestealPerKill > 0f) playerCR.Heal(lifestealPerKill);
        if (killExplosionChance > 0f && !resolvingKillExplosion && Random.value < Mathf.Clamp01(killExplosionChance))
        {
            Vector3 origin = deadEnemy != null ? deadEnemy.transform.position :
                (playerRoot != null ? playerRoot.position : transform.position);
            TriggerKillExplosion(origin);
        }
    }

    private void TriggerKillExplosion(Vector3 position)
    {
        resolvingKillExplosion = true;
        if (useDefaultEffects || killExplosionPrefab != null)
            CrocauEffectFactory.Spawn(killExplosionPrefab, CrocauEffectFactory.EffectKind.Explosion,
                position, Vector3.one * killExplosionRadius * 2f,
                new Color(1f, 0.3f, 0.04f, 0.85f), 0.5f);

        int count = Physics2D.OverlapCircleNonAlloc(position, killExplosionRadius, mutationOverlapBuffer);
        mutationDamagedCount = 0;
        for (int i = 0; i < count; i++)
        {
            Collider2D hit = mutationOverlapBuffer[i];
            if (hit == null) continue;
            CRManager target = hit.GetComponentInParent<CRManager>();
            if (target == null || target.IsDead || target.Type != CRManager.EntityType.Enemy || HasMutationDamaged(target)) continue;
            RememberMutationDamaged(target);
            target.TakeDamage(22f);
        }
        resolvingKillExplosion = false;
    }

    private bool HasMutationDamaged(CRManager target)
    {
        for (int i = 0; i < mutationDamagedCount; i++)
            if (mutationDamagedBuffer[i] == target) return true;
        return false;
    }

    private void RememberMutationDamaged(CRManager target)
    {
        if (mutationDamagedCount < mutationDamagedBuffer.Length)
            mutationDamagedBuffer[mutationDamagedCount++] = target;
    }

    private void UpdateMutationEffects()
    {
        if (playerRoot == null || playerCR == null || playerCR.IsDead) return;

        BdEController bde = BdEController.Instance;
        if (heatAuraStrength > 0f && bde != null && bde.CurrentState == BdEController.EssenceState.Amargo && Time.time >= heatAuraNextTick)
        {
            if (useDefaultEffects || heatAuraPrefab != null)
                CrocauEffectFactory.Spawn(heatAuraPrefab, CrocauEffectFactory.EffectKind.HeatAura,
                    playerRoot.position, Vector3.one * (1.35f + heatAuraStrength),
                    new Color(1f, 0.19f, 0.025f, 0.32f), 0.45f);
            int count = Physics2D.OverlapCircleNonAlloc(playerRoot.position, heatAuraRadius, mutationOverlapBuffer);
            mutationDamagedCount = 0;
            for (int i = 0; i < count; i++)
            {
                Collider2D hit = mutationOverlapBuffer[i];
                if (hit == null) continue;
                CRManager target = hit.GetComponentInParent<CRManager>();
                if (target == null || target.IsDead || target.Type != CRManager.EntityType.Enemy || HasMutationDamaged(target)) continue;
                RememberMutationDamaged(target);
                target.TakeDamage(heatAuraDamage * heatAuraStrength);
            }
            heatAuraNextTick = Time.time + heatAuraTick;
        }

        if (crDrainPerSecond > 0f)
        {
            int nearby = Physics2D.OverlapCircleNonAlloc(playerRoot.position, 4f, mutationOverlapBuffer);
            bool enemyNearby = false;
            for (int i = 0; i < nearby; i++)
            {
                Collider2D hit = mutationOverlapBuffer[i];
                if (hit == null) continue;
                CRManager target = hit.GetComponentInParent<CRManager>();
                if (target != null && target.Type == CRManager.EntityType.Enemy && !target.IsDead)
                {
                    enemyNearby = true;
                    break;
                }
            }
            if (!enemyNearby)
            {
                crDrainAccumulator += Time.deltaTime;
                if (crDrainAccumulator >= 1f)
                {
                    playerCR.SetCR(playerCR.CurrentCR - crDrainPerSecond * crDrainAccumulator);
                    crDrainAccumulator = 0f;
                }
            }
            else crDrainAccumulator = 0f;
        }
    }

    private void OpenActivePowers()
    {
        if (isChoosing || activePowersPanel == null)
            return;

        RefreshActivePowersUI();
        PauseGame();
        isViewingActivePowers = true;
        activePowersPanel.SetActive(true);
    }

    public void CloseActivePowers()
    {
        if (!isViewingActivePowers)
            return;

        isViewingActivePowers = false;
        if (activePowersPanel != null)
            activePowersPanel.SetActive(false);
        RestoreGameTime();
    }

    private void RefreshActivePowersUI()
    {
        if (activePowersText == null)
            return;

        activePowersBuilder.Length = 0;
        activePowersBuilder.Append("PODERES ATIVOS");

        if (activePowers.Count == 0)
        {
            activePowersBuilder.Append("\n\nNenhum poder adquirido ainda.");
        }
        else
        {
            for (int i = 0; i < activePowers.Count; i++)
            {
                GeneratedPower power = activePowers[i];
                activePowersBuilder.Append("\n\n<b>");
                activePowersBuilder.Append(i + 1);
                activePowersBuilder.Append(". ");
                activePowersBuilder.Append(power.rarity);
                activePowersBuilder.Append(" • ");
                activePowersBuilder.Append(power.title);
                activePowersBuilder.Append("</b>\nVANTAGEM: ");
                activePowersBuilder.Append(power.advantageDescription);
                activePowersBuilder.Append("\nDESVANTAGEM: ");
                activePowersBuilder.Append(power.disadvantageDescription);
            }
        }

        activePowersText.text = activePowersBuilder.ToString();
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        isChoosing = false;
        isRevealing = false;
        isViewingActivePowers = false;

        if (selectionPanel != null)
            selectionPanel.SetActive(false);
        if (activePowersPanel != null)
            activePowersPanel.SetActive(false);

        RestoreGameTime();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (cards != null)
        {
            int count = Mathf.Min(3, cards.Length);
            for (int i = 0; i < count; i++)
            {
                if (cards[i] != null && cards[i].selectButton != null && buttonActions[i] != null)
                    cards[i].selectButton.onClick.RemoveListener(buttonActions[i]);
            }
        }

        if (closeActivePowersButton != null)
            closeActivePowersButton.onClick.RemoveListener(CloseActivePowers);
    }

    private void OnValidate()
    {
        intervalSeconds = Mathf.Max(1f, intervalSeconds);
        flipDuration = Mathf.Max(0.05f, flipDuration);
        revealHoldSeconds = Mathf.Max(0f, revealHoldSeconds);
        minimumAdvantagePercent = Mathf.Clamp(minimumAdvantagePercent, 0.01f, 1f);
        maximumAdvantagePercent = Mathf.Clamp(maximumAdvantagePercent, minimumAdvantagePercent, 1f);
        minimumDisadvantagePercent = Mathf.Clamp(minimumDisadvantagePercent, 0.01f, 1f);
        maximumDisadvantagePercent = Mathf.Clamp(maximumDisadvantagePercent, minimumDisadvantagePercent, 1f);
    }
}
