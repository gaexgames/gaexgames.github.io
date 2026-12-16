using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// IA do Cacau Fake.
/// Aproxima-se lentamente do jogador, captura-o dentro de um micro-ondas
/// e permite escapar apertando SPACE várias vezes antes do hit-kill.
/// Não utiliza GunBase nem causa dano a outros inimigos.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(CRManager))]
public sealed class CacauFake : MonoBehaviour
{
    [Header("JOGADOR")]
    [Tooltip("Arraste aqui o objeto RAIZ do jogador. Se vazio, procura a tag Player uma única vez no Awake.")]
    [SerializeField] private Transform playerRoot;
    [Tooltip("Transform opcional usado apenas como alvo de aproximação. Se vazio, usa Player Root.")]
    [SerializeField] private Transform playerTarget;

    [Header("MOVIMENTO")]
    [Tooltip("Velocidade lenta enquanto procura o jogador.")]
    [SerializeField, Min(0f)] private float approachSpeed = 1.05f;
    [Tooltip("Velocidade ainda menor enquanto carrega o jogador no micro-ondas.")]
    [SerializeField, Min(0f)] private float carrySpeed = 0.35f;
    [SerializeField, Min(0f)] private float separationRadius = 1f;
    [SerializeField, Min(0f)] private float separationStrength = 1.2f;
    [Tooltip("Distância necessária para iniciar a captura.")]
    [SerializeField, Min(0.05f)] private float grabDistance = 0.62f;
    [SerializeField, Min(0f)] private float grabCooldown = 2f;

    [Header("MICRO-ONDAS")]
    [Tooltip("Prefab visual do micro-ondas. Pode ter animações próprias.")]
    [SerializeField] private GameObject microwavePrefab;
    [Header("RECOMPENSA EXPLOSIVA AO ESCAPAR")]
    [SerializeField] private GameObject microwaveExplosionPrefab;
    [SerializeField] private bool useDefaultEffects = true;
    [SerializeField, Min(0.1f)] private float escapeExplosionRadius = 4f;
    [SerializeField, Min(0f)] private float escapePushImpulse = 10f;
    [SerializeField] private Transform cameraShakeTarget;
    [SerializeField] private float bitterEssenceReward = 25f;
    [Tooltip("Posição local do micro-ondas em relação ao Cacau Fake enquanto ele carrega o jogador.")]
    [SerializeField] private Vector3 microwaveLocalOffset = new Vector3(0f, 0.35f, 0f);
    [Tooltip("Nome opcional de um filho do prefab do micro-ondas que marca onde o jogador fica dentro dele. Ex.: PlayerAnchor. Deixe vazio para usar o centro do prefab.")]
    [SerializeField] private string playerAnchorChildName = "PlayerAnchor";
    [Tooltip("Deslocamento local usado quando não existe o filho PlayerAnchor.")]
    [SerializeField] private Vector3 playerInsideLocalOffset = Vector3.zero;
    [Tooltip("Distância para o jogador reaparecer atrás do Cacau Fake ao escapar ou receber o hit-kill.")]
    [SerializeField, Min(0f)] private float playerReleaseOffset = 0.65f;

    [Header("ESCAPAR")]
    [Tooltip("Quantidade de apertos de SPACE necessários para escapar.")]
    [SerializeField, Min(1)] private int escapePressesRequired = 18;
    [Tooltip("Tempo disponível para apertar SPACE antes do hit-kill.")]
    [SerializeField, Min(0.5f)] private float escapeTimeLimit = 6f;
    [Tooltip("Dano muito alto aplicado quando o tempo acaba. Ajuste se a vida máxima do jogador for maior.")]
    [SerializeField, Min(1f)] private float hitKillDamage = 999999f;

    [Header("ÁUDIO — OPCIONAL")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip captureSound;
    [SerializeField] private AudioClip escapeSound;
    [SerializeField] private AudioClip hitKillSound;
    [SerializeField, Range(0f, 1f)] private float soundVolume = 0.9f;

    private static readonly HashSet<GameObject> prewarmedEffectPrefabs = new HashSet<GameObject>();
    private static int prewarmedEffectPoolId;

    private Rigidbody2D body;
    private CRManager ownCR;
    private EnemyBasicMovement basicMovement;
    private CRManager playerCR;
    private Rigidbody2D playerBody;
    private BdEController essenceController;

    private bool isCapturing;
    private bool playerWasActive;
    private Transform playerOriginalParent;
    private Vector2 lastMoveDirection = Vector2.right;
    private Vector2 carryDirection = Vector2.right;
    private float captureDeadline;
    private float nextGrabTime;
    private int escapePressCount;
    private float playerCRBeforeCapture;

    private GameObject microwaveInstance;
    private ObjectPoolManager microwavePool;
    private readonly Collider2D[] escapeOverlapBuffer = new Collider2D[96];
    private readonly CRManager[] pushedEnemiesBuffer = new CRManager[96];
    private int pushedEnemiesCount;

    /// <summary>Verdadeiro enquanto o jogador está preso no micro-ondas.</summary>
    public bool IsCapturing => isCapturing;

    /// <summary>Quantidade de apertos de SPACE já registrados na captura atual.</summary>
    public int EscapePressCount => escapePressCount;

    /// <summary>Quantidade de apertos necessários para escapar.</summary>
    public int EscapePressesRequired => escapePressesRequired;

    /// <summary>Tempo restante para escapar; chega a zero quando ocorre o hit-kill.</summary>
    public float EscapeTimeRemaining => isCapturing ? Mathf.Max(0f, captureDeadline - Time.time) : 0f;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        ownCR = GetComponent<CRManager>();

        // Este inimigo possui uma IA própria; evita dois scripts disputando o mesmo Rigidbody2D.
        basicMovement = GetComponent<EnemyBasicMovement>();
        if (basicMovement != null && basicMovement.enabled)
            basicMovement.enabled = false;
        if (GetComponent<CrocauSquashAnimator>() == null)
            gameObject.AddComponent<CrocauSquashAnimator>();

        body.bodyType = RigidbodyType2D.Dynamic;
        body.gravityScale = 0f;
        body.freezeRotation = true;
        body.interpolation = RigidbodyInterpolation2D.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode2D.Discrete;

        if (audioSource == null && (captureSound != null || escapeSound != null || hitKillSound != null))
            audioSource = GetComponent<AudioSource>();

        if (audioSource != null)
        {
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }

        ResolvePlayerReferences();
        if (cameraShakeTarget == null && Camera.main != null) cameraShakeTarget = Camera.main.transform;
        CrocauScreenShake.Prepare(cameraShakeTarget);
        ObjectPoolManager pool = ObjectPoolManager.Instance;
        if (pool != null)
        {
            int poolId = pool.GetInstanceID();
            if (prewarmedEffectPoolId != poolId)
            {
                prewarmedEffectPoolId = poolId;
                prewarmedEffectPrefabs.Clear();
            }
            if (microwavePrefab != null && prewarmedEffectPrefabs.Add(microwavePrefab))
                pool.Prewarm(microwavePrefab, 8);
            if (microwaveExplosionPrefab != null && prewarmedEffectPrefabs.Add(microwaveExplosionPrefab))
                pool.Prewarm(microwaveExplosionPrefab, 16);
        }
    }

    private void OnEnable()
    {
        isCapturing = false;
        escapePressCount = 0;
        nextGrabTime = Time.time + Random.Range(0.1f, 0.5f);

        if (body != null)
        {
            body.simulated = true;
            body.velocity = Vector2.zero;
            body.angularVelocity = 0f;
        }
        EnemySpawnSystem manager = EnemySpawnSystem.Instance;
        if (manager != null && ownCR != null) manager.RegisterIndependentEnemy(ownCR);
    }

    private void Update()
    {
        if (!isCapturing)
            return;

        // O script do Cacau Fake continua ativo mesmo com o jogador desativado.
        bool pressed = Input.GetKeyDown(KeyCode.Space);
        if (!pressed)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                if (Input.GetTouch(i).phase == TouchPhase.Began)
                {
                    pressed = true;
                    break;
                }
            }
        }

        if (pressed)
        {
            escapePressCount++;
            if (escapePressCount >= escapePressesRequired)
            {
                FinishCapture(true, true);
                return;
            }
        }

        if (Time.time >= captureDeadline)
            FinishCapture(false, true);
    }

    private void FixedUpdate()
    {
        if (body == null)
            return;

        if (ownCR != null && ownCR.IsDead)
        {
            if (isCapturing)
                FinishCapture(false, false);
            body.velocity = Vector2.zero;
            return;
        }

        if (isCapturing)
        {
            // O micro-ondas é filho do inimigo e acompanha esse movimento lento.
            Vector2 nextPosition = body.position + carryDirection * (carrySpeed * Time.fixedDeltaTime);
            body.MovePosition(nextPosition);
            return;
        }

        if (playerRoot == null || !playerRoot.gameObject.activeInHierarchy ||
            (playerCR != null && playerCR.IsDead))
        {
            body.velocity = Vector2.zero;
            return;
        }

        Transform target = playerTarget != null ? playerTarget : playerRoot;
        if (target == null)
            return;

        Vector2 toPlayer = (Vector2)target.position - body.position;
        float distanceSquared = toPlayer.sqrMagnitude;
        float grabDistanceSquared = grabDistance * grabDistance;

        if (distanceSquared <= grabDistanceSquared && Time.time >= nextGrabTime)
        {
            StartCapture(toPlayer);
            return;
        }

        if (distanceSquared > 0.0001f)
        {
            lastMoveDirection = toPlayer.normalized;
            Vector2 movementDirection = lastMoveDirection;
            // Mantém os Cacau Fakes espalhados, mas não deixa a separação impedir a captura.
            if (distanceSquared > grabDistanceSquared * 2.25f && separationRadius > 0f)
            {
                EnemySpawnSystem spawner = EnemySpawnSystem.Instance;
                if (spawner != null)
                {
                    Vector2 separation = spawner.CalculateSeparationVector(transform, body.position, separationRadius);
                    movementDirection = (movementDirection + separation * separationStrength).normalized;
                }
            }
            Vector2 nextPosition = body.position + movementDirection * (approachSpeed * Time.fixedDeltaTime);
            body.MovePosition(nextPosition);
        }
        else
        {
            body.velocity = Vector2.zero;
        }
    }

    private void ResolvePlayerReferences()
    {
        if (playerRoot == null && playerTarget != null)
            playerRoot = playerTarget;

        if (playerRoot == null)
        {
            GameObject taggedPlayer = GameObject.FindGameObjectWithTag("Player");
            if (taggedPlayer != null)
                playerRoot = taggedPlayer.transform;
        }

        if (playerRoot == null)
            return;

        if (playerTarget == null)
            playerTarget = playerRoot;

        playerCR = playerRoot.GetComponent<CRManager>();
        if (playerCR == null)
            playerCR = playerRoot.GetComponentInChildren<CRManager>(true);
        if (playerCR == null)
            playerCR = playerRoot.GetComponentInParent<CRManager>();

        if (playerCR != null)
        {
            // Se foi arrastado um filho do jogador, sobe até o objeto que contém o CRManager.
            if (playerRoot != playerCR.transform && playerRoot.IsChildOf(playerCR.transform))
                playerRoot = playerCR.transform;

            playerBody = playerCR.GetComponent<Rigidbody2D>();
        }

        if (playerBody == null)
            playerBody = playerRoot.GetComponent<Rigidbody2D>();
        if (playerBody == null)
            playerBody = playerRoot.GetComponentInChildren<Rigidbody2D>(true);
    }

    private void StartCapture(Vector2 directionToPlayer)
    {
        if (isCapturing || playerRoot == null || !playerRoot.gameObject.activeInHierarchy)
            return;

        if (playerCR == null)
        {
            Debug.LogWarning("CacauFake: o jogador precisa ter CRManager. A captura foi cancelada.", this);
            nextGrabTime = Time.time + grabCooldown;
            return;
        }

        isCapturing = true;
        escapePressCount = 0;
        captureDeadline = Time.time + escapeTimeLimit;
        playerWasActive = playerRoot.gameObject.activeSelf;
        playerCRBeforeCapture = playerCR.CurrentCR;
        playerOriginalParent = playerRoot.parent;

        // Continua na direção em que o Fake estava andando, mas muito lentamente.
        carryDirection = lastMoveDirection.sqrMagnitude > 0.0001f
            ? lastMoveDirection.normalized
            : (directionToPlayer.sqrMagnitude > 0.0001f ? directionToPlayer.normalized : Vector2.right);

        body.velocity = Vector2.zero;
        body.angularVelocity = 0f;

        SpawnMicrowave();

        // O player é colocado dentro do micro-ondas e desativado.
        // EnemyBasicMovement verifica activeInHierarchy e interrompe a perseguição.
        Transform newParent = GetPlayerInsideAnchor();
        playerRoot.SetParent(newParent, true);
        if (microwaveInstance != null && newParent != microwaveInstance.transform)
            playerRoot.localPosition = Vector3.zero;
        else
            playerRoot.localPosition = playerInsideLocalOffset;
        playerRoot.gameObject.SetActive(false);

        PlaySound(captureSound);
    }

    private void SpawnMicrowave()
    {
        if (microwavePrefab == null)
        {
            microwaveInstance = null;
            return;
        }

        Vector3 spawnPosition = transform.TransformPoint(microwaveLocalOffset);
        Quaternion spawnRotation = Quaternion.identity;

        microwavePool = ObjectPoolManager.Instance;

        if (microwavePool != null)
        {
            microwaveInstance = microwavePool.Spawn(microwavePrefab, spawnPosition, spawnRotation);
        }

        if (microwaveInstance != null)
            microwaveInstance.transform.SetParent(transform, true);
    }

    private Transform GetPlayerInsideAnchor()
    {
        if (microwaveInstance == null)
            return transform;

        if (!string.IsNullOrWhiteSpace(playerAnchorChildName))
        {
            Transform anchor = microwaveInstance.transform.Find(playerAnchorChildName);
            if (anchor != null)
                return anchor;
        }

        return microwaveInstance.transform;
    }

    private void FinishCapture(bool escaped, bool applyHitKill)
    {
        if (!isCapturing)
            return;

        isCapturing = false;
        nextGrabTime = Time.time + grabCooldown;

        if (playerRoot != null)
        {
            // Salva a posição atual do micro-ondas antes de tirar o jogador de dentro.
            Vector3 releasePosition = playerRoot.position;
            Vector3 releaseDirection = new Vector3(-carryDirection.x, -carryDirection.y, 0f);
            releasePosition += releaseDirection * playerReleaseOffset;

            playerRoot.SetParent(playerOriginalParent, true);
            playerRoot.position = releasePosition;
            playerRoot.gameObject.SetActive(playerWasActive);
            // CRManager reinicializa objetos ativados pelo pool; restaura a CR real após a captura.
            if (playerCR != null && playerWasActive)
                playerCR.SetCR(playerCRBeforeCapture);
        }

        if (playerBody != null)
        {
            playerBody.velocity = Vector2.zero;
            playerBody.angularVelocity = 0f;
        }

        DespawnMicrowave();

        if (escaped)
        {
            PlaySound(escapeSound);
            TriggerExplosiveEscapeReward();
        }
        else if (applyHitKill && playerCR != null && playerWasActive)
        {
            // O jogador é reativado antes do dano para que CRManager processe a morte normalmente.
            PlaySound(hitKillSound);
            playerCR.TakeDamage(hitKillDamage);
        }

        playerOriginalParent = null;
        escapePressCount = 0;
    }

    private void TriggerExplosiveEscapeReward()
    {
        Vector3 position = transform.position;
        if (useDefaultEffects || microwaveExplosionPrefab != null)
        {
            CrocauEffectFactory.Spawn(microwaveExplosionPrefab, CrocauEffectFactory.EffectKind.Shockwave,
                position, Vector3.one * escapeExplosionRadius * 2f,
                new Color(1f, 0.78f, 0.18f, 0.9f), 0.7f);
        }

        int count = Physics2D.OverlapCircleNonAlloc(position, escapeExplosionRadius, escapeOverlapBuffer);
        pushedEnemiesCount = 0;
        for (int i = 0; i < count; i++)
        {
            Collider2D hit = escapeOverlapBuffer[i];
            if (hit == null) continue;
            CRManager targetCR = hit.GetComponentInParent<CRManager>();
            if (targetCR == null || targetCR.Type != CRManager.EntityType.Enemy || targetCR.IsDead || targetCR == ownCR)
                continue;

            bool duplicate = false;
            for (int j = 0; j < pushedEnemiesCount; j++)
                if (pushedEnemiesBuffer[j] == targetCR) { duplicate = true; break; }
            if (duplicate) continue;
            if (pushedEnemiesCount < pushedEnemiesBuffer.Length)
                pushedEnemiesBuffer[pushedEnemiesCount++] = targetCR;

            Rigidbody2D enemyBody = hit.attachedRigidbody;
            if (enemyBody == null) enemyBody = targetCR.GetComponent<Rigidbody2D>();
            if (enemyBody == null) enemyBody = targetCR.GetComponentInParent<Rigidbody2D>();
            if (enemyBody != null && enemyBody.simulated)
            {
                Vector2 direction = (Vector2)enemyBody.position - (Vector2)position;
                if (direction.sqrMagnitude < 0.0001f) direction = Random.insideUnitCircle;
                enemyBody.AddForce(direction.normalized * escapePushImpulse, ForceMode2D.Impulse);
            }
        }

        if (essenceController == null) essenceController = BdEController.Instance;
        if (essenceController != null)
            essenceController.SetEssenceValue(essenceController.EssenceValue + bitterEssenceReward);
        CrocauScreenShake.Shake(cameraShakeTarget, 0.85f, 0.35f);

        if (ownCR != null && !ownCR.IsDead) ownCR.Kill();
    }

    private void DespawnMicrowave()
    {
        if (microwaveInstance == null)
            return;

        if (microwavePool != null)
            microwavePool.Despawn(microwaveInstance);

        microwaveInstance = null;
        microwavePool = null;
    }

    private void PlaySound(AudioClip clip)
    {
        if (clip != null && audioSource != null)
            audioSource.PlayOneShot(clip, soundVolume);
    }

    private void OnDisable()
    {
        // Se o inimigo for removido pelo pooling durante uma captura, nunca deixa o jogador preso.
        if (isCapturing)
            FinishCapture(false, false);

        if (body != null)
            body.velocity = Vector2.zero;
    }

    private void OnValidate()
    {
        approachSpeed = Mathf.Max(0f, approachSpeed);
        carrySpeed = Mathf.Max(0f, carrySpeed);
        grabDistance = Mathf.Max(0.05f, grabDistance);
        escapePressesRequired = Mathf.Max(1, escapePressesRequired);
        separationRadius = Mathf.Max(0f, separationRadius);
        separationStrength = Mathf.Max(0f, separationStrength);
        escapeTimeLimit = Mathf.Max(0.5f, escapeTimeLimit);
        hitKillDamage = Mathf.Max(1f, hitKillDamage);
        grabCooldown = Mathf.Max(0f, grabCooldown);
        escapeExplosionRadius = Mathf.Max(0.1f, escapeExplosionRadius);
        escapePushImpulse = Mathf.Max(0f, escapePushImpulse);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.8f);
        Gizmos.DrawWireSphere(transform.position, grabDistance);
    }
}
