using UnityEngine;

/// <summary>
/// Controle top-down 2D do jogador do Crocau.
/// PC: WASD. Android/iOS: joystick touch opcional configurado no Inspector.
/// Usa o Input Manager legado da Unity (UnityEngine.Input).
/// Mantém separados os modificadores da Barra da Essência e dos poderes.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D))]
public sealed class PlayerController : MonoBehaviour
{
    [Header("Movimento")]
    [SerializeField, Min(0.1f)]
    [Tooltip("Velocidade-base do jogador em unidades por segundo.")]
    private float moveSpeed = 4.5f;

    [SerializeField]
    [Tooltip("Ao ativar, configura o Rigidbody2D para um jogo top-down (gravidade zero, rotação travada e interpolação).")]
    private bool configureRigidbodyForTopDown = true;

    [Header("Joystick mobile")]
    [SerializeField]
    [Tooltip("Ativa a leitura do joystick touch em dispositivos móveis. Não é usado no PC.")]
    private bool useMobileJoystick = true;

    [SerializeField]
    [Tooltip("Permite controlar o joystick de movimento com mouse no PC.")]
    private bool forceMobileJoystickOnPC = false;

    [SerializeField]
    [Tooltip("Área de fundo do joystick na UI. Deixe vazio para desativar o joystick mobile.")]
    private RectTransform mobileJoystickArea;

    [SerializeField]
    [Tooltip("Imagem/handle que se move dentro da área do joystick. Deve ser filho direto da área e estar centralizado.")]
    private RectTransform mobileJoystickHandle;

    [SerializeField, Range(0.1f, 1f)]
    [Tooltip("Parte do raio da área que o handle pode percorrer.")]
    private float joystickTravelPercent = 0.72f;

    [SerializeField, Range(0f, 0.5f)]
    [Tooltip("Pequena zona morta perto do centro para evitar movimento involuntário.")]
    private float joystickDeadzone = 0.12f;

    [Header("Câmera")]
    [SerializeField]
    [Tooltip("Câmera que seguirá o jogador. Se ficar vazia, será usada a Camera.main.")]
    private Camera targetCamera;

    [SerializeField]
    [Tooltip("Alvo seguido pela câmera. Se ficar vazio, será usado este jogador.")]
    private Transform cameraTarget;

    [SerializeField]
    [Tooltip("Deslocamento da câmera em relação ao alvo. Para uma câmera 2D padrão, o Z costuma ser -10.")]
    private Vector3 cameraOffset = new Vector3(0f, 0f, -10f);

    [SerializeField, Min(0f)]
    [Tooltip("Quanto a câmera olha um pouco à frente da direção do movimento.")]
    private float cameraLookAheadDistance = 0.2f;

    [SerializeField, Min(0.01f)]
    [Tooltip("Tempo de suavização da câmera. Valores menores deixam a câmera mais grudada no jogador.")]
    private float cameraSmoothTime = 0.16f;

    [Header("Animação slime por código")]
    [SerializeField]
    [Tooltip("Desative para usar suas próprias animações com Animator.")]
    private bool useProceduralSquashStretch = true;

    [SerializeField]
    [Tooltip("Transform visual que será deformado. Idealmente, use um filho contendo apenas o SpriteRenderer, para não deformar o Collider2D.")]
    private Transform visualRoot;

    [SerializeField, Range(0f, 0.3f)]
    [Tooltip("Intensidade do estica-e-espreme. Comece com valores baixos para manter o personagem legível.")]
    private float squashStretchAmount = 0.1f;

    [SerializeField, Min(0.1f)]
    [Tooltip("Quantidade de quicadas por segundo enquanto o jogador anda.")]
    private float bounceFrequency = 3.2f;

    [SerializeField, Min(0.1f)]
    [Tooltip("Velocidade com que a animação entra e sai ao começar/parar de andar.")]
    private float animationBlendSpeed = 8f;

    [Header("Idle — respiração suave")]
    [SerializeField, Range(0f, 0.08f)] private float idleBreathAmount = 0.022f;
    [SerializeField, Min(0.1f)] private float idleBreathFrequency = 1.25f;
    [SerializeField, Range(0f, 3f)] private float idleTiltAngle = 1.2f;

    private Rigidbody2D body;
    private Vector2 movementInput;
    private Vector2 mobileJoystickInput;
    private int activeTouchFingerId = -1;
    private Vector2 externalJoystickInput;
    private bool externalJoystickInputActive;
    private Vector3 cameraSmoothVelocity;
    private Vector3 originalVisualScale;
    private Quaternion originalVisualRotation;
    private float animationBlend;
    private bool proceduralAnimationWasApplied;
    private bool warnedAboutMissingJoystick;

    // Modificadores independentes: BdE define a velocidade-base e poderes multiplicam esse valor.
    private float essenceMoveSpeed;
    private float powerMoveSpeedMultiplier = 1f;
    private float chaosMoveSpeedMultiplier = 1f;
    private float adrenalineMoveSpeedMultiplier = 1f;
    private bool moveSpeedInitialized;

    private const float InputEpsilon = 0.0001f;

    public float CurrentMoveSpeed => moveSpeed;
    public float EssenceMoveSpeed => essenceMoveSpeed;
    public float PowerMoveSpeedMultiplier => powerMoveSpeedMultiplier;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();

        // Se outro sistema chamou um setter antes do Awake, preserva o valor já recebido.
        if (!moveSpeedInitialized)
        {
            essenceMoveSpeed = moveSpeed;
            powerMoveSpeedMultiplier = 1f;
            moveSpeedInitialized = true;
        }
        RefreshMoveSpeed();

        if (configureRigidbodyForTopDown)
        {
            body.gravityScale = 0f;
            body.freezeRotation = true;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;
        }

        if (cameraTarget == null)
            cameraTarget = transform;

        if (targetCamera == null)
            targetCamera = Camera.main;

        if (visualRoot == null)
        {
            SpriteRenderer sprite = GetComponentInChildren<SpriteRenderer>();
            // Nunca deformar automaticamente a raiz física do jogador.
            if (sprite != null && sprite.transform != transform)
                visualRoot = sprite.transform;
            else
            {
                useProceduralSquashStretch = false;
                Debug.LogWarning("PlayerController: crie um filho visual (por exemplo Visual/SquashRoot) e atribua-o em Visual Root para usar squash/idle sem deformar o collider.", this);
            }
        }

        if (visualRoot != null)
        {
            originalVisualScale = visualRoot.localScale;
            originalVisualRotation = visualRoot.localRotation;
        }
    }

    private void Start()
    {
        // Evita a câmera atravessar a tela desde a posição inicial da cena.
        if (targetCamera != null && cameraTarget != null)
            targetCamera.transform.position = GetDesiredCameraPosition();
    }

    private void Update()
    {
        // UseMobileJoystick vale em Android/iOS; ForceMobileJoystickOnPC libera mouse no desktop.
        bool joystickEnabled = useMobileJoystick && (Application.isMobilePlatform || forceMobileJoystickOnPC);
        movementInput = joystickEnabled ? ReadMobileJoystick() : ReadKeyboard();

        UpdateProceduralAnimation(Time.deltaTime);
    }

    /// <summary>Define a velocidade-base fornecida pela Barra da Essência.</summary>
    public void SetEssenceMoveSpeed(float speed)
    {
        EnsureMoveSpeedInitialized();
        essenceMoveSpeed = Mathf.Max(0.1f, speed);
        RefreshMoveSpeed();
    }

    /// <summary>Aplica o multiplicador dos poderes sem sobrescrever a velocidade da BdE.</summary>
    public void SetPowerMoveSpeedMultiplier(float multiplier)
    {
        EnsureMoveSpeedInitialized();
        powerMoveSpeedMultiplier = Mathf.Clamp(multiplier, 0.25f, 3f);
        RefreshMoveSpeed();
    }

    /// <summary>Multiplicador temporário dos eventos caóticos; não altera BdE nem poderes.</summary>
    public void SetChaosMoveSpeedMultiplier(float multiplier)
    {
        EnsureMoveSpeedInitialized();
        chaosMoveSpeedMultiplier = Mathf.Clamp(multiplier, 0.1f, 4f);
        RefreshMoveSpeed();
    }

    /// <summary>Multiplicador independente do Modo Pingo Quente.</summary>
    public void SetAdrenalineMoveSpeedMultiplier(float multiplier)
    {
        EnsureMoveSpeedInitialized();
        adrenalineMoveSpeedMultiplier = Mathf.Clamp(multiplier, 0.1f, 3f);
        RefreshMoveSpeed();
    }

    private void EnsureMoveSpeedInitialized()
    {
        if (moveSpeedInitialized) return;
        essenceMoveSpeed = moveSpeed;
        powerMoveSpeedMultiplier = 1f;
        moveSpeedInitialized = true;
    }

    private void RefreshMoveSpeed()
    {
        moveSpeed = Mathf.Max(0.1f, essenceMoveSpeed * powerMoveSpeedMultiplier * chaosMoveSpeedMultiplier * adrenalineMoveSpeedMultiplier);
    }

    private void FixedUpdate()
    {
        if (body == null) return;

        Vector2 nextPosition = body.position + movementInput * moveSpeed * Time.fixedDeltaTime;
        body.MovePosition(nextPosition);
    }

    private void LateUpdate()
    {
        if (targetCamera == null || cameraTarget == null) return;

        Vector3 desiredPosition = GetDesiredCameraPosition();
        targetCamera.transform.position = Vector3.SmoothDamp(
            targetCamera.transform.position,
            desiredPosition,
            ref cameraSmoothVelocity,
            Mathf.Max(0.01f, cameraSmoothTime));
    }

    /// <summary>Recebe vetor analógico do componente MovementJoystickInput da UI.</summary>
    public void SetExternalJoystickInput(Vector2 input)
    {
        externalJoystickInput = Vector2.ClampMagnitude(input, 1f);
        externalJoystickInputActive = true;
    }

    public void ClearExternalJoystickInput()
    {
        externalJoystickInput = Vector2.zero;
        externalJoystickInputActive = false;
    }

    public void SetForceMobileJoystickOnPC(bool enabled)
    {
        forceMobileJoystickOnPC = enabled;
        ResetMobileJoystick();
    }

    private Vector2 ReadKeyboard()
    {
        float horizontal = 0f;
        float vertical = 0f;

        if (Input.GetKey(KeyCode.A)) horizontal -= 1f;
        if (Input.GetKey(KeyCode.D)) horizontal += 1f;
        if (Input.GetKey(KeyCode.S)) vertical -= 1f;
        if (Input.GetKey(KeyCode.W)) vertical += 1f;

        // Impede que andar na diagonal seja mais rápido que andar em linha reta.
        return Vector2.ClampMagnitude(new Vector2(horizontal, vertical), 1f);
    }

    private Vector2 ReadMobileJoystick()
    {
        if (externalJoystickInputActive)
            return externalJoystickInput;

        if (!useMobileJoystick)
        {
            ResetMobileJoystick();
            return Vector2.zero;
        }

        if (mobileJoystickArea == null)
        {
            if (!warnedAboutMissingJoystick)
            {
                Debug.LogWarning(
                    "PlayerController: atribua a área do joystick mobile no Inspector ou desative 'Use Mobile Joystick'.",
                    this);
                warnedAboutMissingJoystick = true;
            }
            return Vector2.zero;
        }

        // Continua acompanhando o mesmo dedo mesmo se ele sair dos limites visuais do joystick.
        if (activeTouchFingerId >= 0)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.fingerId != activeTouchFingerId) continue;

                if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled)
                {
                    ResetMobileJoystick();
                    return Vector2.zero;
                }

                UpdateJoystickFromScreenPosition(touch.position);
                return mobileJoystickInput;
            }

            // O dedo deixou de existir sem uma fase Ended/Canceled observável.
            ResetMobileJoystick();
            return Vector2.zero;
        }

        // Só captura um dedo novo se ele começar dentro da área do joystick.
        Camera uiCamera = GetJoystickUICamera();
        for (int i = 0; i < Input.touchCount; i++)
        {
            Touch touch = Input.GetTouch(i);
            if (touch.phase != TouchPhase.Began) continue;

            if (RectTransformUtility.RectangleContainsScreenPoint(mobileJoystickArea, touch.position, uiCamera))
            {
                activeTouchFingerId = touch.fingerId;
                UpdateJoystickFromScreenPosition(touch.position);
                return mobileJoystickInput;
            }
        }

        return Vector2.zero;
    }

    private void UpdateJoystickFromScreenPosition(Vector2 screenPosition)
    {
        Camera uiCamera = GetJoystickUICamera();
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                mobileJoystickArea,
                screenPosition,
                uiCamera,
                out Vector2 localPoint))
        {
            mobileJoystickInput = Vector2.zero;
            return;
        }

        Vector2 offsetFromCenter = localPoint - mobileJoystickArea.rect.center;
        float maxRadius = Mathf.Min(mobileJoystickArea.rect.width, mobileJoystickArea.rect.height)
                          * 0.5f * joystickTravelPercent;

        if (maxRadius <= InputEpsilon)
        {
            mobileJoystickInput = Vector2.zero;
            return;
        }

        Vector2 clampedOffset = Vector2.ClampMagnitude(offsetFromCenter, maxRadius);
        if (mobileJoystickHandle != null)
            mobileJoystickHandle.anchoredPosition = clampedOffset;

        Vector2 rawInput = clampedOffset / maxRadius;
        float magnitude = rawInput.magnitude;
        if (magnitude <= joystickDeadzone)
        {
            mobileJoystickInput = Vector2.zero;
            return;
        }

        // Remove a zona morta e preserva a intensidade analógica do joystick.
        float adjustedMagnitude = Mathf.InverseLerp(joystickDeadzone, 1f, magnitude);
        mobileJoystickInput = rawInput.normalized * adjustedMagnitude;
    }

    private Camera GetJoystickUICamera()
    {
        Canvas canvas = mobileJoystickArea.GetComponentInParent<Canvas>();
        if (canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay)
            return null;
        return canvas.worldCamera;
    }

    private void ResetMobileJoystick()
    {
        activeTouchFingerId = -1;
        mobileJoystickInput = Vector2.zero;
        externalJoystickInput = Vector2.zero;
        externalJoystickInputActive = false;
        if (mobileJoystickHandle != null)
            mobileJoystickHandle.anchoredPosition = Vector2.zero;
    }

    private Vector3 GetDesiredCameraPosition()
    {
        Vector3 desiredPosition = cameraTarget.position + cameraOffset;
        if (cameraLookAheadDistance > 0f && movementInput.sqrMagnitude > InputEpsilon)
            desiredPosition += (Vector3)(movementInput.normalized * cameraLookAheadDistance);
        return desiredPosition;
    }

    private void UpdateProceduralAnimation(float deltaTime)
    {
        if (!useProceduralSquashStretch)
        {
            // Restaura a escala uma única vez ao desligar a animação por código.
            // Depois disso, um Animator pode controlar o visual sem ser sobrescrito.
            if (proceduralAnimationWasApplied && visualRoot != null)
            {
                visualRoot.localScale = originalVisualScale;
                proceduralAnimationWasApplied = false;
            }
            return;
        }

        if (visualRoot == null) return;
        proceduralAnimationWasApplied = true;

        bool isMoving = movementInput.sqrMagnitude > InputEpsilon;
        animationBlend = Mathf.MoveTowards(
            animationBlend,
            isMoving ? 1f : 0f,
            animationBlendSpeed * deltaTime);

        float movementWave = Mathf.Sin(Time.time * bounceFrequency * Mathf.PI * 2f);
        float idleWave = Mathf.Sin(Time.time * idleBreathFrequency * Mathf.PI * 2f);
        float idleBlend = 1f - animationBlend;
        float stretch = movementWave * squashStretchAmount * animationBlend + idleWave * idleBreathAmount * idleBlend;
        float horizontalScale = 1f - stretch * 0.65f;
        float verticalScale = 1f + stretch;

        visualRoot.localScale = new Vector3(
            originalVisualScale.x * horizontalScale,
            originalVisualScale.y * verticalScale,
            originalVisualScale.z);
        visualRoot.localRotation = originalVisualRotation * Quaternion.Euler(0f, 0f, idleWave * idleTiltAngle * idleBlend);
    }

    private void OnDisable()
    {
        ResetMobileJoystick();
        if (proceduralAnimationWasApplied && visualRoot != null)
        {
            visualRoot.localScale = originalVisualScale;
            visualRoot.localRotation = originalVisualRotation;
            proceduralAnimationWasApplied = false;
        }
    }

    private void OnValidate()
    {
        moveSpeed = Mathf.Max(0.1f, moveSpeed);
        cameraSmoothTime = Mathf.Max(0.01f, cameraSmoothTime);
        bounceFrequency = Mathf.Max(0.1f, bounceFrequency);
        animationBlendSpeed = Mathf.Max(0.1f, animationBlendSpeed);
        idleBreathFrequency = Mathf.Max(0.1f, idleBreathFrequency);
        joystickTravelPercent = Mathf.Clamp(joystickTravelPercent, 0.1f, 1f);
        joystickDeadzone = Mathf.Clamp(joystickDeadzone, 0f, 0.5f);
    }
}
