CROCAU v0.3.0 — PACOTE DE SCRIPTS UNITY

O ZIP inclui todos os scripts C# da pasta assets, os componentes novos e o shader do flash branco.

IMPLEMENTADO
- Player e inimigos: IgnoreLayerCollision entre as layers Player e Enemy, evitando que a horda bloqueie fisicamente o jogador. Os ataques continuam sendo calculados por distância.
- Ataque em 360 graus: attackOnlyWhenFacingTarget já permanece desligado por padrão; o ataque é validado pela distância entre o corpo do inimigo e o alvo.
- Squash & Stretch: a escala da animação é multiplicativa e convive com o derretimento do CRManager.
- Sementes de Cacau: CRManager pode soltar 1–3 sementes por morte de inimigo. CocoaSeedDrop usa ObjectPoolManager, impulso inicial, ímã e coleta por trigger/distância.
- Carteira: CocoaWallet persiste sementes via PlayerPrefs e atualiza um TMP_Text separado. O áudio de coleta é opcional e tem pitch crescente em sequências rápidas.
- CacauFake: perseguição lenta com separação; contato aplica hit-kill. A lógica antiga de micro-ondas/captura foi removida.
- Invasão: ChaosEventManager agora usa CacauFakeInvasion, com 3–4 unidades ao redor do jogador em raio configurável (padrão 8).
- GunBase: AutoNearestEnemy é o modo inicial, usa OverlapCircleNonAlloc e atira automaticamente no inimigo vivo mais próximo. F ou ToggleAimMode alterna para mouse; SetAutoAimEnabled pode ser ligado a botão de UI.
- Knockback: tiros aplicam impulso aos Rigidbody2D dos inimigos.
- Poderes: cartas comuns aparecem reveladas; a roleta/anomalia permanece oculta. Primeira escolha: 12 s ou 10 abates. Intervalo: 25 s.
- BdE: modo Amargo usa velocidade 3.7 e +1.5 disparos/s; ao entrar no estado, gera onda de calor com dano, empurrão e screen shake.
- Joysticks: AimJoystick passou a rastrear pointer ID; MovementJoystickInput traz entrada via EventSystem para mouse/Android.

CONFIGURAÇÃO OBRIGATÓRIA NO INSPECTOR
1. LAYERS: crie as layers exatamente como Player e Enemy. Coloque o jogador na layer Player e todos os colliders do inimigo na layer Enemy. EnemySpawnSystem ignora apenas esse par.
2. SEMENTES: crie um prefab visual de semente com SpriteRenderer, Rigidbody2D (Gravity Scale 0) e Collider2D. Adicione CocoaSeedDrop. Em cada prefab de inimigo, no componente CRManager, atribua o prefab no campo Cocoa Seed Prefab e configure min/max entre 1 e 3. CRManager faz Prewarm no ObjectPoolManager.
3. CARTEIRA: adicione CocoaWallet a um objeto persistente da HUD e atribua o TMP_Text. PickupAudioSource/PickupClip são opcionais. A carteira usa a chave PlayerPrefs Crocau_CocoaSeeds_v1 e permanece entre sessões.
4. PONTUAÇÃO: CocoaWallet tenta chamar no ScoreManager um método AddScore(int/float), AddPoints(int/float) ou AddBonusPoints(int/float), caso exista. Se seu ScoreManager usa outro nome, conecte a pontuação pelo método correspondente ao seu projeto.
5. PONTUAÇÃO DA CARTEIRA: no CocoaWallet, abra onScoreAwarded e conecte o método público do ScoreManager que adiciona pontos. Se não configurar evento, o código tenta os nomes AddScore/AddPoints/AddBonusPoints.
6. JOYSTICK DE MOVIMENTO: adicione MovementJoystickInput ao painel de fundo do joystick, atribua PlayerController, Background e Handle. O Canvas precisa ter GraphicRaycaster e a cena precisa ter EventSystem. Para usar mouse no PC, marque Force Mobile Joystick On PC no PlayerController. O joystick de mira continua no AimJoystick.
7. MIRA AUTOMÁTICA: confirme que Hit Layers no GunBase inclui a layer Enemy. F alterna AutoNearestEnemy/Mouse; um botão de UI pode chamar ToggleAimMode ou SetAutoAimEnabled.
8. FLASH BRANCO: o shader está em assets/CrocauWhiteFlash.shader. Crie um Material usando o shader Crocau/WhiteFlash e atribua em White Flash Material Asset no CRManager para evitar que o shader seja removido no build. Sem material atribuído, o código tenta Shader.Find como fallback.

OBSERVAÇÕES
- O projeto usa Unity e componentes já existentes (TimerGame, ScoreManager, CrocauEffectFactory, ObjectPoolManager, etc.). Os prefabs e referências de cena são configurados no Inspector, não podem ser reconstruídos apenas com scripts.
- Os novos efeitos e colecionáveis usam ObjectPoolManager. Áreas de deteção usam OverlapCircleNonAlloc.
- Os campos de AudioClip existentes continuam opcionais; não há arquivos de áudio embutidos no pacote.
- Validação estática de conteúdo/estrutura não substitui abrir a cena na Unity. É necessário compilar no Editor, ligar as referências e testar física, UI, prefab, pooling e layers.
