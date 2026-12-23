using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Beijing.HanoiMvp
{
    /// <summary>
    /// Minimal runnable desktop prototype (mouse + keyboard) for 《岁序金轮：汉诺塔夺宝》.
    /// Everything visual here is a Unity built-in primitive / built-in Standard material / OS font.
    /// No unreviewed third-party art, music, textures or fonts are embedded in this MVP.
    /// </summary>
    public sealed class HanoiMvpGame : MonoBehaviour
    {
        public Material transparentMaterial;

        private enum Phase { Intro, AwaitStart, Playing, Unlocking, Won, Lost }
        private enum RingMove { None, Lift, Hover, Lower }
        private enum ButtonKind { Primary, Secondary, Danger }
        // Opening cinematic: minimal "UFO chases a fleeing ram head across a blue planet, chains seize it, a
        // blackout, an eye-opening reveal, then a floating parchment that explains the rules + a 破 button.
        private enum IntroStage { FlyIn, Flee, Seize, Rescue, Blackout, BlinkIn, Parchment }

        // ------------------------------------------------------------------ constants
        private const float RefW = 1920f;
        private const float RefH = 1080f;
        // ---- three bust-topped columns as Hanoi pegs; four hollow toothed rings sleeve onto them
        private const float StageTop = 0.10f;
        private static readonly float[] PegX = { -2.25f, 0f, 2.25f };
        // All three columns sit on the same depth plane: moving a ring between columns never changes
        // its perspective size (no apparent grow/shrink from the middle column being closer).
        private static readonly float[] PegZOff = { 0f, 0f, 0f };
        private const float PegZ = 1.05f;
        private const float ColumnBaseTop = 0.38f;    // rings rest here (also base/tiers top)
        private const float ColumnShaftTop = 2.23f;   // top of fluted shaft / start of capital
        private const float ColumnAbacusTop = 2.44f;  // busts sit here
        private const float ShaftRBottom = 0.205f;
        private const float ShaftRTop = 0.165f;
        private const float BustHeight = 1.00f;
        private const float RingGap = 0.012f;
        private const float DiskThickness = 0.18f;    // legacy name kept for ghost / state helpers (actual per-ring RingHeight)
        // Ring sizes indexed by disk id 1..7 (smallest .. largest). Difficulty N uses disks 1..N.
        private static readonly float[] RingHeight = { 0f, 0.130f, 0.145f, 0.160f, 0.175f, 0.190f, 0.205f, 0.220f };
        // Strict size ladder: RingTipR[d] < RingBodyR[d+1] for every d, so a smaller ring can never
        // visually overlap or outgrow the next larger ring even at its longest tooth.
        private static readonly float[] RingBodyR = { 0f, 0.375f, 0.460f, 0.545f, 0.630f, 0.715f, 0.800f, 0.885f };
        private static readonly float[] RingTipR  = { 0f, 0.450f, 0.535f, 0.620f, 0.705f, 0.790f, 0.875f, 0.960f };
        private static readonly float[] RingBoreR = { 0f, 0.275f, 0.2875f, 0.300f, 0.3125f, 0.325f, 0.3375f, 0.350f };
        private static readonly int[]   RingTeeth = { 0, 15, 16, 18, 19, 21, 23, 25 };
        private const float HoverLift = 0.32f;        // held ring floats this far above its source / target slot (no scale pop, no zoom-in)
        private const float UnlockDuration = 4.0f;    // ring rush + ram awakening + eye beams tear the chains -> gate seal shatters -> result
        private const float SealBurstDelay = 0.48f;   // seconds after the final placement before the gate seal shatters
        private const float ChainBeamStart = 0.20f;
        private const float ChainBeamEnd = 1.20f;
        private const float ChainTearTime = 0.34f;    // eye beams strike the chains; links break outward in a short ripple
        private const float ChainGravity = 4.8f;
        private const float FailResetDelay = 0.8f;
        private const float FailOverlayDelay = 1.0f;
        // Opening: wide establishing shot (subject does NOT dominate). Gameplay: push in so the pillars + rings fill most of the frame.
        private static readonly Vector3 CamGameplayPos = new Vector3(0f, 3.20f, -4.25f);
        private static readonly Vector3 CamGameplayLook = new Vector3(0f, 1.95f, 1.05f);
        private static readonly Vector3 CamIntroPos = new Vector3(0f, 2.60f, -7.20f);
        private static readonly Vector3 CamIntroLook = new Vector3(0f, 2.20f, 1.05f);
        private const float IntroBlendDuration = 1.50f;
        private static readonly Color AmbientGameplay = new Color(80f / 255f, 96f / 255f, 100f / 255f, 1f);
        private static readonly Color AmbientIntro = new Color(44f / 255f, 54f / 255f, 60f / 255f, 1f);
        private static readonly Color Gold = C(215, 180, 106);
        private static readonly Color GoldSoft = C(176, 141, 76);
        private static readonly Color Ivory = C(239, 233, 219);
        private static readonly Color Muted = C(154, 172, 171);
        private static readonly Color Mint = C(143, 211, 184);
        private static readonly Color Amber = C(234, 178, 92);
        private static readonly Color Danger = C(241, 132, 116);
        private static readonly Color DangerSoft = C(226, 112, 98);
        private static readonly Color JadeDark = C(10, 24, 26);

        // ------------------------------------------------------------------ state
        private readonly List<int>[] pegs = { new List<int>(), new List<int>(), new List<int>() };
        private Phase phase = Phase.Intro;
        private bool paused;
        private bool automationRunning;

        private float remaining = HanoiRules.TimeLimitSeconds;
        private bool timerRunning;
        private bool warn30, warn10;
        private int moves, violations;
        private int attempt = 1;

        private int heldDisk;         // 0 = none
        private int heldFrom = -1;
        private int candidatePeg = -1;
        private bool candidateLegal;
        private int hoverPeg = -1;
        private int hoverDisk;

        // ---- keyboard navigation (arrows / WASD move, Enter / Space confirm)
        private int keyboardPeg;              // currently selected column (0/1/2) for keyboard play
        private bool keyboardPegActive;       // whether a keyboard column cursor is shown
        private readonly List<Rect> focusButtons = new List<Rect>();   // buttons in the current menu (top -> bottom order)
        private int focusIndex = -1;          // currently highlighted button index
        private int menuContextId = -1;       // which menu is shown (0 none, 1 intro, 2 pause, 3 won, 4 lost); resets focus on change

        private float unlockStart;
        private float lostStart;
        private bool boardAutoReset;
        private bool resultPanelVisible;
        private bool resultDismissed;

        private float finalElapsed;
        private int finalMoves;
        private int finalViolations;
        private int finalStars;
        private string finalRank = "";
        private string finalRankNote = "";

        private readonly float[] diskFlash = new float[8];
        private string toast = "";
        private float toastUntil;
        private bool toastDanger;

        private int numDisks = 4;      // current difficulty: 4 简单 / 5 困难 / 6 挑战 / 7 极限
        // ------------------------------------------------------------------ world refs
        private Camera cam;
        private Transform mainSceneRoot;       // hides the hall scene during the intro cinematic
        private Transform orbTf;
        private Vector3 orbBasePos;
        private Material orbMat;
        private Light orbLight;
        private readonly Color orbEmission = C(255, 196, 108);

        private Material gateMat;
        private Light gateLight;
        private TextMesh gateLabel;
        private float gateGlow;
        private static readonly Color GateDimEmission = C(66, 46, 22) * 0.55f;
        private static readonly Color GateBrightEmission = C(255, 182, 80) * 1.85f;
        private static readonly Color GateLabelDim = C(120, 104, 76);
        private static readonly Color GateLabelOpen = C(255, 233, 184);

        private readonly Transform[] diskTf = new Transform[8];
        private readonly Material[] diskMats = new Material[8];
        private readonly Collider[] diskColliders = new Collider[8];
        private readonly Vector3[] diskTargetPos = new Vector3[8];
        private readonly float[] ringSpin = new float[8];
        private readonly Color baseDiskEmission = C(70, 48, 16) * 0.20f;

        // ---- ring motion controller (one active animated ring; constant scale 1 at all times, no enlarge pop)
        private RingMove ringMove = RingMove.None;
        private int animDisk;
        private float animT;
        private float animDur = 0.2f;
        private Vector3 animFrom;
        private Vector3 animTo;
        private Vector3 animFinalPos;
        private float gearRush = 4f;                  // ring spin speed (deg/s): idle ~4 (stable size), rushing during awakening

        private GameObject ghost;
        private Material ghostMat;
        private readonly GameObject[] beams = new GameObject[3];
        private readonly Material[] beamMats = new Material[3];
        private readonly GameObject[] kbCursor = new GameObject[3];      // keyboard column cursor: flat ring at column base
        private readonly Material[] kbCursorMats = new Material[3];
        private readonly GameObject[] kbCursorBeam = new GameObject[3];  // full-height glow column wrapping the selected column
        private readonly Material[] kbCursorBeamMats = new Material[3];

        // ---- opening tableau / camera direction
        private Light keyLight;
        private Light fillLight;
        private Light introKeyLight;
        private readonly Light[] introRimLights = new Light[2];
        private float introPresence = 1f;
        private bool introBlendActive;
        private float introBlendStart;
        private float camBlend;

        // ---- opening cinematic (UFO + blue planet + fleeing ram + seizing chains + blackout + parchment)
        private IntroStage introStage = IntroStage.FlyIn;
        private float introStageT;             // time within the current stage
        private float introStageEnter;         // unscaled time when the current stage began
        private Transform introRoot;           // isolated cosmic scene, hidden once gameplay starts
        private Transform introCam;            // independent camera for the intro scene
        private Transform ufoTf;
        private Transform planetTf;
        private Transform introRamTf;          // the fleeing ram head (reuses RamBust)
        private Transform introRamWrap;        // wrapper that orients/positions the ram head in space
        private Transform[][] introChains;     // seizing chains: 5 chains x several torus-like links each
        private const int IntroChainLinks = 12; // links per chain (dense enough to read as interlocked chain)
        private Mesh introChainMesh;           // torus-link mesh for the intro chains
        private Transform rescueUfoTf;         // second UFO that dives in to rescue
        private float eyeBlink;                // 0 = closed (black), 1 = fully open
        private Vector3 introRamVel;
        private Vector3 ufoHome;
        private Vector3 introRamFleePos;   // where the ram finishes growing and begins fleeing

        // ---- seal (intact during play, shatters once on the final placement)
        private const int SealRingFragments = 12;
        private const int SealInnerFragments = 8;
        private const int SealSparkCount = 44;
        private const int SealRayCount = 12;
        private Transform sealRoot;
        private Transform[] sealShards;
        private Vector3[] sealShardHome;
        private Quaternion[] sealShardHomeRot;
        private Vector3[] sealShardVel;
        private Vector3[] sealShardSpin;
        private Material[] sealShardMats;
        private Color[] sealShardBaseEmit;
        private Transform sealCore;
        private Vector3 sealCoreHome;
        private Vector3 sealCoreVel;
        private Vector3 sealCoreSpin;
        private Material sealCoreMat;
        private Transform[] sealSparks;
        private Vector3[] sealSparkVel;
        private float[] sealSparkLife;
        private Material sealSparkMat;
        private Transform[] sealRays;
        private float[] sealRayBaseScale;
        private Material sealRayMat;
        private Transform sealShock;
        private MeshRenderer sealShockRenderer;
        private Material sealShockMat;
        private Light sealLight;
        private bool sealBuilt;
        private bool sealBroken;
        private bool sealBurstStarted;
        private float sealBreakAt = -1f;

        // ---- chains binding the ram + awakening eyes + twin light beams
        private static readonly Vector3 RamBasePos = new Vector3(0f, ColumnAbacusTop + 0.003f, PegZ + PegZOff[1]);
        private static readonly Vector2 EyeN = new Vector2(0.066f, 0.682f);   // ram-local (x, y) of the closed eyes
        private const float EyeNZ = -0.102f;
        private Transform ramBustTf;
        private Vector3 ramBustHomePos;
        private Quaternion ramBustHomeRot;
        private Material ramBustMat;
        private Color ramBustBaseEmission;
        private Material chainMat;
        private Color chainBaseEmission;
        private Material lockMat;
        private readonly Color lockBaseEmission = C(140, 92, 36) * 0.55f;
        private Mesh chainLinkMesh;
        private Transform chainRoot;
        private readonly List<Transform> chainPieces = new List<Transform>();
        private readonly List<Vector3> chainPieceHome = new List<Vector3>();
        private readonly List<Quaternion> chainPieceHomeRot = new List<Quaternion>();
        private readonly List<Vector3> chainPieceBaseScale = new List<Vector3>();
        private readonly List<Vector3> chainPieceVel = new List<Vector3>();
        private readonly List<Vector3> chainPieceSpin = new List<Vector3>();
        private readonly List<float> chainPieceBreakAt = new List<float>();
        private readonly List<bool> chainPieceBroken = new List<bool>();
        private readonly Material[] eyeMats = new Material[2];
        private readonly Transform[] eyeGlow = new Transform[2];
        private readonly Transform[] eyeBeams = new Transform[2];
        private Material eyeBeamCoreMat;
        private Material eyeBeamGlowMat;
        private Light eyeLight;
        private Light chainBurstLight;
        private readonly Vector3[] eyeBeamDir = new Vector3[2];
        private readonly Vector3[] eyeBeamOrigin = new Vector3[2];
        private const float EyeBeamLength = 2.5f;
        private const int ChainSparkCount = 24;
        private Transform[] chainSparks;
        private Vector3[] chainSparkVel;
        private float[] chainSparkLife;
        private Material chainSparkMat;
        private bool chainSparksActive;
        private readonly System.Random chainRng = new System.Random(20261223);
        private readonly Color eyeDormantEmit = C(150, 92, 40) * 0.55f;
        private Vector3 chainKnot;                    // world point where the twin eye beams cross the front chains

        // ------------------------------------------------------------------ UI refs
        private Texture2D whiteTex;
        private Texture2D parchmentTexture;   // the aged parchment (CC0, Nia Mi "Old Paper Pack")
        private Font uiFont;
        private GUIStyle workLabel;
        private readonly List<Rect> blockRects = new List<Rect>();
        private Vector2 guiMouse;

        // ------------------------------------------------------------------ audio
        // BGM + SFX are loaded from Resources/Audio (see _provenance.json for sources/licenses).
        private AudioSource bgmSource;          // looping tense background music
        private AudioSource sfxSource;          // one-shot SFX (pick "哒" / place "咔")
        private AudioClip bgmTense;             // "Garg Oilers" (CC0) — 52 s suspense loop
        private AudioClip sfxRingPick;          // "metalClick" (Kenney CC0) — 提起齿环 "哒"
        private AudioClip sfxRingPlace;         // "impactMetal_medium_000" (Kenney CC0) — 落座 "咔"

        // ================================================================== LIFECYCLE
        private void Awake()
        {
            InitUi();
            BuildWorld();
            BuildIntroCinematic();
            InitAudio();
            ApplyDifficulty(numDisks);   // set up default difficulty (4 rings) so rules/timer are consistent
            ResetBoardCore();
            LayoutDisks();
            ShowToast("先读规则、观察盘面都不扣时；点击“进入圣殿”开始。", 3.0f, false);
        }

        // ================================================================== AUDIO
        /// <summary>Creates BGM + SFX audio sources and loads the curated clips from Resources/Audio.</summary>
        private void InitAudio()
        {
            // BGM source: looping, spatial-blend 0 (2D), gentle volume so it stays under the SFX.
            bgmSource = gameObject.AddComponent<AudioSource>();
            bgmSource.playOnAwake = false;
            bgmSource.loop = true;
            bgmSource.spatialBlend = 0f;
            bgmSource.volume = 0.42f;

            // SFX source: one-shot "哒"/"咔" effects, slightly louder.
            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.loop = false;
            sfxSource.spatialBlend = 0f;
            sfxSource.volume = 0.9f;

            bgmTense = Resources.Load<AudioClip>("Audio/BGM_tense");
            sfxRingPick = Resources.Load<AudioClip>("Audio/sfx_ring_pick");
            sfxRingPlace = Resources.Load<AudioClip>("Audio/sfx_ring_place");
        }

        private void PlayPickSfx()
        {
            if (sfxSource != null && sfxRingPick != null) sfxSource.PlayOneShot(sfxRingPick);
        }

        private void PlayPlaceSfx()
        {
            if (sfxSource != null && sfxRingPlace != null) sfxSource.PlayOneShot(sfxRingPlace);
        }

        /// <summary>Starts the tense BGM when a round actually begins; fades it out on win/lose.</summary>
        private void StartBgm()
        {
            if (bgmSource == null || bgmTense == null || bgmSource.isPlaying) return;
            bgmSource.clip = bgmTense;
            bgmSource.Play();
        }

        private void StopBgm()
        {
            if (bgmSource != null && bgmSource.isPlaying) bgmSource.Stop();
        }

        private void Start()
        {
            Application.targetFrameRate = 60;
            string[] args = Environment.GetCommandLineArgs();
            string smokeOut = ArgValue(args, "-mvpSmokeOut");
            string shotDir = ArgValue(args, "-mvpShotDir");
            bool smoke = HasArg(args, "-mvpSmokeTest");
            bool shot = !string.IsNullOrEmpty(shotDir);

            if (!Application.isEditor)
            {
                Screen.SetResolution(1600, 900, false);
            }

            if (smoke)
            {
                automationRunning = true;
                StartCoroutine(DebugSmokeRoutine(smokeOut));
            }
            else if (shot)
            {
                automationRunning = true;
                StartCoroutine(DebugShotRoutine(shotDir));
            }
        }

        private static bool HasArg(string[] args, string key)
        {
            for (int i = 0; i < args.Length; i++) if (args[i] == key) return true;
            return false;
        }

        private static string ArgValue(string[] args, string key)
        {
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == key) return args[i + 1];
            return "";
        }

        // ================================================================== UPDATE
        private void Update()
        {
            float dt = Time.deltaTime;
            for (int d = 1; d <= numDisks; d++) if (diskFlash[d] > 0f) diskFlash[d] = Mathf.Max(0f, diskFlash[d] - dt);

            if (!automationRunning)
            {
                HandleKeyboard();
                HandleMouseWorld();
                HandleMenuNavigation();
            }

            TickPhaseTimers();

            if (phase == Phase.Playing && timerRunning && !paused)
            {
                remaining -= dt;
                if (remaining <= 30f && !warn30)
                {
                    warn30 = true;
                    ShowToast("时砂将尽，岁门仍闭。剩余 30 秒。", 2.3f, true);
                }
                if (remaining <= 10f && !warn10)
                {
                    warn10 = true;
                    ShowToast("只剩十息！", 1.8f, true);
                }
                if (remaining <= 0f)
                {
                    remaining = 0f;
                    FailRound();
                }
            }

            UpdateRingAnim(dt);
            UpdateDiskAndGuideVisuals();
            UpdateEnvironmentAnimation(dt);
            UpdateSeal(dt);
            UpdateChains(dt);
            UpdateCinematics(dt);
            UpdateIntroCinematic(dt);
            UpdateToastExpiry();
        }

        private void TickPhaseTimers()
        {
            if (phase == Phase.Unlocking)
            {
                if (Time.time - unlockStart >= UnlockDuration)
                {
                    phase = Phase.Won;
                    resultDismissed = false;
                    resultPanelVisible = true;
                }
            }
            else if (phase == Phase.Lost)
            {
                float t = Time.unscaledTime - lostStart;
                if (!boardAutoReset && t >= FailResetDelay)
                {
                    boardAutoReset = true;
                    ResetBoardCore();
                    heldDisk = 0;
                    heldFrom = -1;
                    candidatePeg = -1;
                    LayoutDisks();
                }
                if (!resultPanelVisible && t >= FailOverlayDelay)
                {
                    resultPanelVisible = true;
                }
            }
        }

        private static bool ConfirmKeyDown()
        {
            return Input.GetKeyDown(KeyCode.Return)
                || Input.GetKeyDown(KeyCode.KeypadEnter)
                || Input.GetKeyDown(KeyCode.Space);
        }

        private static bool LeftKeyDown()
        {
            return Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A);
        }

        private static bool RightKeyDown()
        {
            return Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D);
        }

        private static bool UpKeyDown()
        {
            return Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W);
        }

        private static bool DownKeyDown()
        {
            return Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S);
        }

        private void HandleKeyboard()
        {
            bool enter = ConfirmKeyDown();

            if (phase == Phase.Intro)
            {
                // Enter advances non-parchment cinematic stages; the parchment "破" button is confirmed via menu focus.
                if (enter && introStage != IntroStage.Parchment) SetIntroStage(IntroStage.Parchment);
                return;
            }

            if (phase == Phase.Unlocking) return;

            // ---- Won / Lost panels are navigated with the menu focus (see HandleMenuNavigation in Update).
            //      Enter here only reopens a dismissed result panel.
            if (phase == Phase.Won)
            {
                if (!resultPanelVisible && (enter || Input.GetKeyDown(KeyCode.Menu))) ReopenResult();
                return;
            }

            if (phase == Phase.Lost)
            {
                return; // "再试一次" is confirmed through menu focus
            }

            // ---- gameplay / pre-start: column cursor + pick/place + pause/cancel
            if (phase == Phase.AwaitStart || phase == Phase.Playing)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) { TogglePause(); return; }

                if (paused)
                {
                    return; // pause menu is navigated in HandleMenuNavigation
                }

                if (Input.GetMouseButtonDown(1) && heldDisk > 0) { CancelHeld("已取消，齿环滑回原位。", true); return; }

                // move the keyboard column cursor left / right
                if (LeftKeyDown()) { MoveKeyboardPeg(-1); }
                if (RightKeyDown()) { MoveKeyboardPeg(+1); }

                // while holding a ring, keep the candidate column in sync with the cursor so the ring previews its landing
                if (heldDisk > 0 && keyboardPegActive)
                {
                    candidatePeg = keyboardPeg;
                    candidateLegal = keyboardPeg != heldFrom && HanoiRules.CanPlace(heldDisk, pegs[keyboardPeg]);
                    hoverPeg = keyboardPeg;
                }

                // Enter / Space: pick the top ring of the selected column, or place the held ring there
                if (enter)
                {
                    if (heldDisk > 0)
                    {
                        candidatePeg = keyboardPeg;
                        candidateLegal = keyboardPeg != heldFrom && HanoiRules.CanPlace(heldDisk, pegs[keyboardPeg]);
                        ReleaseHeldAtCandidate();
                    }
                    else
                    {
                        int top = TopDiskOnPeg(keyboardPeg);
                        if (top > 0) { keyboardPegActive = true; TryPickDisk(top); }
                        else ShowToast(HanoiRules.PegNames[keyboardPeg] + " 已空，无可取齿环。", 1.6f, true);
                    }
                }
            }
        }

        /// <summary>Moves the keyboard column cursor left/right (wraps across the three columns).</summary>
        private void MoveKeyboardPeg(int dir)
        {
            keyboardPegActive = true;
            keyboardPeg = (keyboardPeg + dir + 3) % 3;
        }

        /// <summary>Top (smallest) disk id currently on a column, or 0 when empty.</summary>
        private int TopDiskOnPeg(int peg)
        {
            if (peg < 0 || peg >= 3 || pegs[peg].Count == 0) return 0;
            return pegs[peg][pegs[peg].Count - 1];
        }

        // ================================================================== MOUSE WORLD INPUT
        private bool PointerOverUi()
        {
            if (blockRects.Count == 0) return false;
            float sx = Screen.width / RefW;
            float sy = Screen.height / RefH;
            Vector2 p = new Vector2(Input.mousePosition.x / sx, (Screen.height - Input.mousePosition.y) / sy);
            for (int i = 0; i < blockRects.Count; i++) if (blockRects[i].Contains(p)) return true;
            return false;
        }

        private void HandleMouseWorld()
        {
            if (!(phase == Phase.AwaitStart || phase == Phase.Playing) || paused)
            {
                hoverDisk = 0;
                return;
            }

            if (PointerOverUi())
            {
                hoverDisk = 0;
                return;
            }

            if (cam == null) return;
            Ray ray = cam.ScreenPointToRay(Input.mousePosition);

            if (heldDisk > 0)
            {
                // keyboard driving: keep the candidate column in sync with the keyboard cursor, not the mouse.
                if (keyboardPegActive)
                {
                    candidatePeg = keyboardPeg;
                    candidateLegal = keyboardPeg != heldFrom && HanoiRules.CanPlace(heldDisk, pegs[keyboardPeg]);
                    hoverPeg = keyboardPeg;
                    return;
                }
                UpdateCandidateFromRay(ray);
                if ((ringMove == RingMove.Hover || ringMove == RingMove.Lift) && Input.GetMouseButtonDown(0)) ReleaseHeldAtCandidate();
                return;
            }

            hoverDisk = 0;
            RaycastHit hit;
            if (Physics.Raycast(ray, out hit, 30f))
            {
                int d = DiskIdFromCollider(hit.collider);
                if (d > 0) hoverDisk = d;
            }

            if (Input.GetMouseButtonDown(0) && hoverDisk > 0)
            {
                keyboardPegActive = false; // switch back to mouse mode on a mouse pick
                TryPickDisk(hoverDisk);
            }
        }

        private void UpdateCandidateFromRay(Ray ray)
        {
            candidatePeg = -1;
            candidateLegal = false;
            if (heldDisk <= 0 || Mathf.Abs(ray.direction.z) < 1e-5f) return;

            // perspective-correct column picking: compare the cursor ray with each column axis at its own depth.
            // Columns are 2.25 m apart, so the nearest column within 1.75 m always wins (no dead zones).
            int best = -1;
            float bestDx = 1.75f;
            for (int i = 0; i < 3; i++)
            {
                float ti = (PegWorldZ(i) - ray.origin.z) / ray.direction.z;
                if (ti <= 0f) continue;
                float xi = ray.origin.x + ray.direction.x * ti;
                float dx = Mathf.Abs(xi - PegX[i]);
                if (dx < bestDx)
                {
                    bestDx = dx;
                    best = i;
                }
            }
            candidatePeg = best;
            if (best >= 0)
            {
                hoverPeg = best;
                candidateLegal = best != heldFrom && HanoiRules.CanPlace(heldDisk, pegs[best]);
            }
        }

        private int DiskIdFromCollider(Collider col)
        {
            if (col == null) return 0;
            for (int d = 1; d <= numDisks; d++) if (diskColliders[d] == col) return d;
            return 0;
        }

        // ================================================================== GAMEPLAY ACTIONS
        private void BeginFromIntro()
        {
            if (phase != Phase.Intro) return;
            // restore the hall scene (in case the intro cinematic was showing)
            if (introRoot != null) introRoot.gameObject.SetActive(false);
            if (mainSceneRoot != null) mainSceneRoot.gameObject.SetActive(true);
            cam.enabled = true;
            if (introCam != null) introCam.GetComponent<Camera>().enabled = false;
            attempt = 1;
            introBlendActive = true;
            introBlendStart = Time.unscaledTime;
            StartFreshRound("点击柱顶齿环拿起；首次成功取环，时砂才会启动。");
        }

        private void ReplayAfterWon()
        {
            if (phase != Phase.Won) return;
            attempt++;
            StartFreshRound("星盘已复位，可再启一局。");
        }

        private void RetryAfterLost()
        {
            if (phase != Phase.Lost) return;
            attempt++;
            StartFreshRound("星盘已复位，时砂重燃。拿起柱顶齿环可再次挑战。");
        }

        /// <summary>Result-panel difficulty switch: applies the chosen tier and immediately starts a fresh round.</summary>
        private void ChangeDifficultyAndRestart(int disks)
        {
            if (phase != Phase.Won && phase != Phase.Lost) return;
            ApplyDifficulty(disks);
            attempt++;
            StartFreshRound("已切换至「" + HanoiRules.DifficultyName(numDisks) + "」 · " + numDisks + " 环，星盘复位。");
        }

        private void ResetFromPause()
        {
            paused = false;
            attempt++;
            StartFreshRound("已重置星盘，时砂回到 03:00。");
        }

        private void StartFreshRound(string message)
        {
            paused = false;
            phase = Phase.AwaitStart;
            timerRunning = false;
            remaining = HanoiRules.TimeLimitSeconds;
            warn30 = false;
            warn10 = false;
            moves = 0;
            violations = 0;
            heldDisk = 0;
            heldFrom = -1;
            candidatePeg = -1;
            candidateLegal = false;
            hoverPeg = -1;
            hoverDisk = 0;
            keyboardPeg = 0;
            keyboardPegActive = false;
            focusIndex = 0;
            boardAutoReset = false;
            resultPanelVisible = false;
            resultDismissed = false;
            for (int d = 1; d <= numDisks; d++) diskFlash[d] = 0f;
            ResetSeal();
            ResetChains();
            ResetBoardCore();
            LayoutDisks();
            StopBgm();   // tense BGM restarts on the first pick of the new round
            ShowToast(message, 2.6f, false);
        }

        private void ResetBoardCore()
        {
            pegs[0].Clear();
            pegs[1].Clear();
            pegs[2].Clear();
            for (int d = numDisks; d >= 1; d--) pegs[0].Add(d);
        }

        private bool TryPickDisk(int disk)
        {
            if (phase != Phase.AwaitStart && phase != Phase.Playing) return false;
            if (paused || heldDisk > 0) return false;
            if (disk < 1 || disk > numDisks) return false;

            // finish any previous released-ring animation first so only one ring is in flight
            if (animDisk != 0) FinishAnim();

            int peg = HanoiRules.FindDiskPeg(pegs, disk);
            if (peg < 0) return false;
            int idx = pegs[peg].IndexOf(disk);
            if (idx != pegs[peg].Count - 1)
            {
                violations++;
                diskFlash[disk] = 0.35f;
                ShowToast("只能拿最上面的齿环。", 2.0f, true);
                return false;
            }

            heldDisk = disk;
            heldFrom = peg;
            candidatePeg = -1;
            candidateLegal = false;
            hoverPeg = peg;
            hoverDisk = 0;
            StartPickAnim(disk, peg);
            PlayPickSfx();

            if (phase == Phase.AwaitStart)
            {
                phase = Phase.Playing;
                timerRunning = true;
                warn30 = false;
                warn10 = false;
                StartBgm();
                ShowToast("时砂已动。守序而行，莫让光阴空耗。", 2.6f, false);
            }
            return true;
        }

        private void ReleaseHeldAtCandidate()
        {
            if (heldDisk <= 0) return;
            int disk = heldDisk;
            int from = heldFrom;
            int to = candidatePeg;

            if (to < 0)
            {
                CancelHeld("未对准任何立柱，齿环已回到原位。", true);
                return;
            }
            if (to == from)
            {
                CancelHeld("已放回原位。", true);
                return;
            }
            if (!HanoiRules.CanPlace(disk, pegs[to]))
            {
                violations++;
                diskFlash[disk] = 0.35f;
                ShowToast("大齿环不能压在小齿环上。", 2.2f, true);
                CancelHeld(null, false);
                return;
            }

            pegs[from].RemoveAt(pegs[from].Count - 1);
            pegs[to].Add(disk);
            moves++;
            heldDisk = 0;
            heldFrom = -1;
            candidatePeg = -1;
            candidateLegal = false;
            hoverPeg = -1;
            RefreshDiskTargets();
            StartPlaceAnim(disk, RingSlotPos(to, pegs[to].Count - 1));
            PlayPlaceSfx();
            ShowToast("已落柱：" + disk + " 号齿环 → " + HanoiRules.PegNames[to], 1.5f, false);

            if (HanoiRules.IsSolved(pegs)) CompleteWin();
        }

        private void CancelHeld(string message, bool showToast)
        {
            if (heldDisk <= 0) return;
            int disk = heldDisk;
            int origin = heldFrom;
            Vector3 landing = RingSlotPos(origin, pegs[origin].Count - 1);

            if (ringMove == RingMove.Lift)
            {
                // cancelled before the ring finished rising: snap straight back onto its column slot
                animDisk = 0; ringMove = RingMove.None; animT = 0f;
                RefreshDiskTargets();
                diskTf[disk].position = landing;
                diskTf[disk].localScale = Vector3.one;
                diskTf[disk].rotation = Quaternion.Euler(0f, ringSpin[disk], 0f);
                SetDiskCollider(disk, true);
                if (ghost != null) ghost.SetActive(false);
            }
            else
            {
                StartPlaceAnim(disk, landing);
            }

            heldDisk = 0;
            heldFrom = -1;
            candidatePeg = -1;
            candidateLegal = false;
            hoverPeg = -1;
            if (showToast && !string.IsNullOrEmpty(message)) ShowToast(message, 1.6f, false);
        }

        private void PauseGame()
        {
            if (paused || !(phase == Phase.AwaitStart || phase == Phase.Playing)) return;
            if (heldDisk > 0) CancelHeld(null, false);
            paused = true;
            if (bgmSource != null && bgmSource.isPlaying) bgmSource.Pause();
            ShowToast("已暂停：时砂冻结，齿环归位。", 1.6f, false);
        }

        private void ResumePause()
        {
            if (!paused) return;
            paused = false;
            if (bgmSource != null && bgmSource.clip != null && !bgmSource.isPlaying) bgmSource.UnPause();
            ShowToast("继续挑战。", 1.2f, false);
        }

        private void TogglePause()
        {
            if (paused) ResumePause();
            else PauseGame();
        }

        private void CompleteWin()
        {
            timerRunning = false;
            phase = Phase.Unlocking;
            unlockStart = Time.time;
            resultPanelVisible = false;
            resultDismissed = false;
            heldDisk = 0;
            heldFrom = -1;
            candidatePeg = -1;
            candidateLegal = false;

            finalElapsed = Mathf.Clamp(HanoiRules.TimeLimitSeconds - remaining, 0f, HanoiRules.TimeLimitSeconds);
            finalMoves = moves;
            finalViolations = violations;
            finalStars = HanoiRules.EvaluateRank(finalElapsed, finalViolations, out finalRank, out finalRankNote);
            StopBgm();
            TriggerSealBreak();
            ShowToast("四环归羊——瑞羊觉醒，枷锁尽碎！", 2.2f, false);
        }

        private void FailRound()
        {
            if (phase != Phase.Playing) return;
            timerRunning = false;
            if (heldDisk > 0) CancelHeld(null, false);
            finalElapsed = HanoiRules.TimeLimitSeconds;
            finalMoves = moves;
            finalViolations = violations;
            finalStars = 0;
            finalRank = "";
            finalRankNote = "";
            phase = Phase.Lost;
            lostStart = Time.unscaledTime;
            boardAutoReset = false;
            resultPanelVisible = false;
            resultDismissed = false;
            paused = false;
            StopBgm();
            ShowToast("时砂流尽，岁门暂闭……", 1.9f, true);
        }

        private void ContinueViewing()
        {
            if (phase != Phase.Won || !resultPanelVisible) return;
            resultPanelVisible = false;
            resultDismissed = true;
            ShowToast("结算面板已收起，按 Enter 可重新打开。", 2.2f, false);
        }

        private void ReopenResult()
        {
            if (phase != Phase.Won || !resultDismissed) return;
            resultPanelVisible = true;
            resultDismissed = false;
        }

        private void QuitGame()
        {
#if UNITY_EDITOR
            EditorApplication.isPlaying = false;
#else
            Application.Quit(0);
#endif
        }

        // ================================================================== RING STACK + MOTION
        private static float PegWorldZ(int peg) => PegZ + PegZOff[peg];

        private float StackSpan(int peg, int count)
        {
            float h = 0f;
            for (int i = 0; i < count; i++) h += RingHeight[pegs[peg][i]] + RingGap;
            return h;
        }

        /// <summary>Resting centre of the ring at logical stack index (0 = bottom / largest on that column).</summary>
        private Vector3 RingSlotPos(int peg, int index)
        {
            int d = pegs[peg][index];
            float y = ColumnBaseTop + StackSpan(peg, index) + RingHeight[d] * 0.5f;
            return new Vector3(PegX[peg], y, PegWorldZ(peg));
        }

        /// <summary>Landing centre for `disk` if it becomes slot `countExisting` on `peg`.</summary>
        private Vector3 LandingPos(int peg, int disk, int countExisting)
        {
            float y = ColumnBaseTop + StackSpan(peg, countExisting) + RingHeight[disk] * 0.5f;
            return new Vector3(PegX[peg], y, PegWorldZ(peg));
        }

        private Vector3 PreviewLandingPos(int peg)
        {
            int existing = pegs[peg].Count;
            if (heldDisk > 0 && peg == heldFrom) existing -= 1;
            return LandingPos(peg, heldDisk, existing);
        }

        private void RefreshDiskTargets()
        {
            for (int p = 0; p < 3; p++)
                for (int i = 0; i < pegs[p].Count; i++)
                    diskTargetPos[pegs[p][i]] = RingSlotPos(p, i);
        }

        /// <summary>Instantly snaps every ring onto its column stack slot (reset / retry / startup).</summary>
        private void LayoutDisks()
        {
            RefreshDiskTargets();
            animDisk = 0; ringMove = RingMove.None; animT = 0f;
            for (int d = 1; d <= HanoiRules.MaxDisks; d++)
            {
                if (diskTf[d] == null) continue;
                bool active = d <= numDisks;
                diskTf[d].gameObject.SetActive(active);
                if (!active) continue;
                SetDiskCollider(d, true);
                diskTf[d].localScale = Vector3.one;
                diskTf[d].position = diskTargetPos[d];
                diskTf[d].rotation = Quaternion.Euler(0f, ringSpin[d], 0f);
            }
            if (heldDisk > 0) SetDiskCollider(heldDisk, false);
            if (ghost != null) ghost.SetActive(false);
        }

        private void SetDiskCollider(int disk, bool enabled)
        {
            if (diskColliders[disk] != null) diskColliders[disk].enabled = enabled;
        }

        private bool IsTopDisk(int disk)
        {
            int peg = HanoiRules.FindDiskPeg(pegs, disk);
            return peg >= 0 && pegs[peg].Count > 0 && pegs[peg][pegs[peg].Count - 1] == disk;
        }

        /// <summary>Resting centre for `disk` as the next ring on `peg`, raised by HoverLift (picked / carried preview).</summary>
        private Vector3 HoverPoint(int peg, int disk, int existingCount)
        {
            return LandingPos(peg, disk, existingCount) + Vector3.up * HoverLift;
        }

        /// <summary>
        /// While held, the ring floats at true size (scale 1, no zoom-in carry lane) above the column under the
        /// cursor. With no column selected it stays above its origin column.
        /// </summary>
        private Vector3 HeldHoverTarget()
        {
            int peg = candidatePeg >= 0 ? candidatePeg : (hoverPeg >= 0 ? hoverPeg : heldFrom);
            if (peg < 0) return animTo;
            int existing = pegs[peg].Count;
            if (peg == heldFrom) existing = Mathf.Max(0, existing - 1);
            return HoverPoint(peg, heldDisk, existing);
        }

        /// <summary>Instantly completes an in-flight (already released) ring animation.</summary>
        private void FinishAnim()
        {
            if (animDisk == 0) return;
            int d = animDisk;
            if (heldDisk == d) return;
            diskTf[d].localScale = Vector3.one;
            diskTf[d].position = animFinalPos;
            diskTf[d].rotation = Quaternion.Euler(0f, ringSpin[d], 0f);
            SetDiskCollider(d, true);
            ringMove = RingMove.None; animDisk = 0; animT = 0f;
        }

        /// <summary>Pick-up: the ring rises straight off its column to the hover height. Scale never changes.</summary>
        private void StartPickAnim(int d, int peg)
        {
            if (animDisk != 0 && heldDisk == 0) FinishAnim();
            animDisk = d; animT = 0f;
            animFrom = diskTf[d].position;
            animTo = HoverPoint(peg, d, Mathf.Max(0, pegs[peg].Count - 1));
            animFinalPos = animTo;
            animDur = 0.16f;
            ringMove = RingMove.Lift;
            SetDiskCollider(d, false);
        }

        /// <summary>Release: the ring simply lowers from its hover height onto the landing slot (constant scale).</summary>
        private void StartPlaceAnim(int d, Vector3 landing)
        {
            if (animDisk != 0 && animDisk != d && heldDisk == 0) FinishAnim();
            animDisk = d; animT = 0f;
            animFinalPos = landing;
            animFrom = diskTf[d].position;
            animTo = landing;
            float dist = Vector3.Distance(animFrom, animTo);
            animDur = Mathf.Clamp(dist / 3.6f, 0.10f, 0.24f);
            ringMove = RingMove.Lower;
            SetDiskCollider(d, false);
        }

        /// <summary>
        /// Advances ring hover / lower animations and spins the rings. All rings are rigid at scale 1:
        /// no collapse, no pop, no enlargement during pick-up or movement. On unlock the whole set rushes.
        /// </summary>
        private void UpdateRingAnim(float dt)
        {
            bool rush = phase == Phase.Unlocking || phase == Phase.Won;
            float rushTarget = phase == Phase.Unlocking ? 540f : 320f;
            gearRush = Mathf.MoveTowards(gearRush, rush ? rushTarget : 4f, dt * (rush ? 2800f : 700f));

            for (int d = 1; d <= numDisks; d++)
            {
                if (diskTf[d] == null) continue;
                diskTf[d].localScale = Vector3.one;   // hard-lock true size every frame: no grow/shrink from any path
                float sp;
                if (d == heldDisk) sp = 26f;
                else sp = (d % 2 == 0 ? -1f : 1f) * gearRush * (1f - (d - 1) * 0.045f);
                ringSpin[d] += dt * sp;
                if (d != animDisk) diskTf[d].rotation = Quaternion.Euler(0f, ringSpin[d], 0f);
            }

            if (animDisk == 0) return;
            int a = animDisk;
            Transform tf = diskTf[a];
            animT += dt;
            float u = Mathf.Clamp01(animT / Mathf.Max(0.001f, animDur));
            float sm = Mathf.SmoothStep(0f, 1f, u);
            switch (ringMove)
            {
                case RingMove.Lift:
                    tf.position = Vector3.Lerp(animFrom, animTo, sm);
                    tf.rotation = Quaternion.Euler(0f, ringSpin[a], 0f);
                    if (u >= 1f)
                    {
                        tf.position = animTo;
                        animT = 0f;
                        ringMove = RingMove.Hover;
                    }
                    break;
                case RingMove.Hover:
                    if (heldDisk == a)
                    {
                        Vector3 target = HeldHoverTarget();
                        animTo = target;
                        animFinalPos = target;
                        tf.position = Vector3.Lerp(tf.position, target, 1f - Mathf.Exp(-13f * dt));
                        tf.rotation = Quaternion.Euler(0f, ringSpin[a], 0f);
                    }
                    break;
                case RingMove.Lower:
                    tf.position = Vector3.Lerp(animFrom, animTo, sm);
                    tf.rotation = Quaternion.Euler(0f, ringSpin[a], 0f);
                    if (u >= 1f)
                    {
                        tf.position = animFinalPos;
                        tf.rotation = Quaternion.Euler(0f, ringSpin[a], 0f);
                        SetDiskCollider(a, true);
                        ringMove = RingMove.None; animDisk = 0; animT = 0f;
                        RefreshDiskTargets();
                    }
                    break;
            }
        }

        private void UpdateDiskAndGuideVisuals()
        {
            bool gameplay = (phase == Phase.AwaitStart || phase == Phase.Playing) && !paused;
            bool rush = phase == Phase.Unlocking || phase == Phase.Won;
            // ---- disk emission: hover, held, error flash, rush glow
            for (int d = 1; d <= numDisks; d++)
            {
                Color em = baseDiskEmission;
                if (gameplay && heldDisk == 0 && hoverDisk == d && IsTopDisk(d)) em += C(255, 214, 140) * 0.95f;
                if (heldDisk == d) em += C(255, 220, 150) * 0.55f;
                if (d == animDisk && ringMove == RingMove.Lift) em += C(255, 222, 156) * 0.70f;
                if (rush) em += C(255, 190, 92) * (0.62f + 0.26f * Mathf.Sin(Time.unscaledTime * 9f + d * 1.3f));
                if (diskFlash[d] > 0f) em = Color.Lerp(em, C(255, 56, 38) * 1.8f, Mathf.Clamp01(diskFlash[d] / 0.25f));
                diskMats[d].SetColor("_EmissionColor", em);
            }

            // ---- landing halo on the column currently under the cursor
            bool gameplayNow = (phase == Phase.AwaitStart || phase == Phase.Playing) && !paused;
            if (heldDisk > 0 && ringMove != RingMove.Lower && candidatePeg >= 0 && gameplayNow)
            {
                ghost.SetActive(true);
                Vector3 land = PreviewLandingPos(candidatePeg);
                // horizontal halo around the target column at the height of the ring's top face
                ghost.transform.position = new Vector3(land.x, land.y + RingHeight[heldDisk] * 0.5f + 0.02f, land.z);
                ghost.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                float gs = RingTipR[heldDisk] * 1.14f;
                ghost.transform.localScale = new Vector3(gs, gs, 1f);
                Color gc = candidatePeg == heldFrom ? C(196, 196, 182) : (candidateLegal ? C(140, 236, 172) : C(255, 98, 84));
                gc.a = 0.55f + 0.20f * Mathf.Sin(Time.unscaledTime * 6f);
                SetTransparentColor(ghostMat, gc);
            }
            else
            {
                ghost.SetActive(false);
            }

            Color? c0 = null, c1 = null, c2 = null;
            if (heldDisk > 0 && candidatePeg >= 0 && gameplayNow)
            {
                Color c = candidatePeg == heldFrom ? C(190, 188, 172) : (candidateLegal ? C(140, 235, 176) : C(255, 104, 88));
                c.a = 0.14f + 0.05f * Mathf.Sin(Time.unscaledTime * 5f);
                if (candidatePeg == 0) c0 = c; else if (candidatePeg == 1) c1 = c; else c2 = c;
            }
            else if (rush)
            {
                Color a = C(255, 205, 110);
                a.a = 0.11f + 0.04f * Mathf.Sin(Time.unscaledTime * 3f);
                c1 = a;
            }

            ApplyBeam(0, c0);
            ApplyBeam(1, c1);
            ApplyBeam(2, c2);

            // ---- keyboard column cursor: show a gold flat ring under the selected column only
            UpdateKeyboardCursorVisual();
        }

        private void UpdateKeyboardCursorVisual()
        {
            bool show = (phase == Phase.AwaitStart || phase == Phase.Playing) && !paused && keyboardPegActive;
            float pulse = 0.55f + 0.35f * Mathf.Sin(Time.unscaledTime * 5f);
            for (int p = 0; p < 3; p++)
            {
                bool active = show && p == keyboardPeg;

                if (kbCursor[p] != null)
                {
                    if (active && !kbCursor[p].activeSelf) kbCursor[p].SetActive(true);
                    else if (!active && kbCursor[p].activeSelf) kbCursor[p].SetActive(false);
                    if (active) SetTransparentColor(kbCursorMats[p], C(255, 196, 82, pulse));
                }

                if (kbCursorBeam[p] != null)
                {
                    if (active && !kbCursorBeam[p].activeSelf) kbCursorBeam[p].SetActive(true);
                    else if (!active && kbCursorBeam[p].activeSelf) kbCursorBeam[p].SetActive(false);
                    if (active)
                    {
                        // whole-column glow: alpha + subtle hue pulse makes the selected column read clearly
                        float a = 0.22f + 0.16f * pulse;
                        SetTransparentColor(kbCursorBeamMats[p], C(255, 206, 96, a));
                    }
                }
            }
        }

        private void ApplyBeam(int peg, Color? color)
        {
            if (beams[peg] == null) return;
            if (color.HasValue)
            {
                if (!beams[peg].activeSelf) beams[peg].SetActive(true);
                SetTransparentColor(beamMats[peg], color.Value);
            }
            else if (beams[peg].activeSelf)
            {
                beams[peg].SetActive(false);
            }
        }

        private static void SetTransparentColor(Material m, Color c)
        {
            if (m != null && m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        private void UpdateEnvironmentAnimation(float dt)
        {
            float openTarget = (phase == Phase.Won || (phase == Phase.Unlocking && sealBurstStarted)) ? 1f : 0f;
            // the seal no longer eases open: once it shatters the gate blazes in ~0.18 s with an extra burst
            gateGlow = Mathf.MoveTowards(gateGlow, openTarget, dt * (openTarget > 0f ? 5.2f : 2.6f));
            float burst = (sealBroken && sealBreakAt >= 0f) ? Mathf.Exp(-(Time.unscaledTime - sealBreakAt) * 4.2f) : 0f;
            if (gateMat != null) gateMat.SetColor("_EmissionColor", Color.Lerp(GateDimEmission, GateBrightEmission, gateGlow) * (1f + burst * 0.85f));
            if (gateLight != null) gateLight.intensity = Mathf.Lerp(0.50f, 4.2f, gateGlow) + burst * 2.4f;
            if (gateLabel != null) gateLabel.color = Color.Lerp(GateLabelDim, GateLabelOpen, gateGlow);

            float slow = Mathf.Sin(Time.time * 1.25f);
            if (orbTf != null) orbTf.position = orbBasePos + Vector3.up * (Mathf.Sin(Time.time * 0.8f) * 0.018f);
            if (orbMat != null) orbMat.SetColor("_EmissionColor", orbEmission * (1.45f + 0.25f * slow + gateGlow * 0.75f));
            if (orbLight != null) orbLight.intensity = 1.5f + 0.25f * slow + gateGlow * 1.1f;
        }

        private void ShowToast(string message, float seconds, bool danger)
        {
            toast = message ?? "";
            toastUntil = Time.unscaledTime + Mathf.Max(0.2f, seconds);
            toastDanger = danger;
        }

        private void UpdateToastExpiry()
        {
            if (!string.IsNullOrEmpty(toast) && Time.unscaledTime >= toastUntil) toast = "";
        }

        // ================================================================== WORLD BUILD
        private static Color C(int r, int g, int b, float a = 1f)
        {
            return new Color(r / 255f, g / 255f, b / 255f, a);
        }

        private static Material NewMat(Color color, float metallic, float smoothness, Color emission, float emissionIntensity)
        {
            Shader sh = Shader.Find("Standard");
            if (sh == null) sh = Shader.Find("Legacy Shaders/Diffuse");
            Material m = new Material(sh);
            m.SetColor("_Color", color);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
            if (emissionIntensity > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission * emissionIntensity);
            }
            return m;
        }

        private static Material NewTransparent(Material template, Color color)
        {
            Shader sh = template != null ? template.shader : Shader.Find("HanoiMvp/UnlitTransparent");
            Material m = new Material(sh);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            return m;
        }

        private GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, Vector3? euler = null, bool keepCollider = false)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = pos;
            if (euler.HasValue) go.transform.rotation = Quaternion.Euler(euler.Value);
            go.transform.localScale = scale;
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
            if (!keepCollider)
            {
                Collider col = go.GetComponent<Collider>();
                if (col != null) col.enabled = false;
            }
            return go;
        }

        private TextMesh MakeText(string name, Transform parent, Vector3 pos, string text, float fontSize, float charSize, Color color, TextAnchor anchor, int lineSpacing = 10)
        {
            GameObject go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = pos;
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.font = uiFont;
            tm.fontSize = Mathf.RoundToInt(fontSize);
            tm.characterSize = charSize;
            tm.anchor = anchor;
            tm.alignment = TextAlignment.Center;
            tm.lineSpacing = lineSpacing;
            tm.richText = false;
            tm.color = color;
            tm.text = text;
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = uiFont.material;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return tm;
        }

        private Light MakePointLight(string name, Transform parent, Vector3 pos, Color color, float intensity, float range)
        {
            GameObject go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = pos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            return l;
        }

        // ================================================================== SEAL + CINEMATICS
        private static readonly Vector3 SealCenter = new Vector3(0f, 3.72f, 4.10f);

        /// <summary>
        /// Builds the gate seal: 12 outer ring sectors + 8 inner petal sectors + a bronze hub,
        /// plus pooled sparks, rays, a shockwave ring and a burst light for the one-time break.
        /// </summary>
        private void BuildSeal(Transform fx)
        {
            GameObject rootGo = new GameObject("SealRoot");
            rootGo.transform.SetParent(fx, false);
            rootGo.transform.position = SealCenter;
            sealRoot = rootGo.transform;

            int total = SealRingFragments + SealInnerFragments;
            sealShards = new Transform[total];
            sealShardHome = new Vector3[total];
            sealShardHomeRot = new Quaternion[total];
            sealShardVel = new Vector3[total];
            sealShardSpin = new Vector3[total];
            sealShardMats = new Material[total];
            sealShardBaseEmit = new Color[total];

            Color ember = C(222, 146, 58);
            int idx = 0;
            for (int i = 0; i < SealRingFragments; i++)
            {
                float mid = (i + 0.5f) * (360f / SealRingFragments);
                float half = (360f / SealRingFragments) * 0.5f - 0.9f;
                float rIn = 0.565f, rOut = 0.825f;
                Vector2 dir = new Vector2(Mathf.Cos(mid * Mathf.Deg2Rad), Mathf.Sin(mid * Mathf.Deg2Rad));
                Vector2 pivot = dir * ((rIn + rOut) * 0.5f);
                Mesh mesh = ProceduralMeshes.CreateRingSector(rIn, rOut, mid - half, mid + half, 0.040f, 10, pivot);
                GameObject go = new GameObject("SealRing_" + i);
                go.transform.SetParent(sealRoot, false);
                go.transform.localPosition = new Vector3(pivot.x, pivot.y, 0f);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                Material mat = NewMat(C(48, 68, 62), 0.45f, 0.50f, ember * 0.26f, 1f);
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                sealShards[idx] = go.transform;
                sealShardHome[idx] = go.transform.localPosition;
                sealShardHomeRot[idx] = Quaternion.identity;
                sealShardMats[idx] = mat;
                sealShardBaseEmit[idx] = ember * 0.26f;
                idx++;
            }
            for (int i = 0; i < SealInnerFragments; i++)
            {
                float mid = (i + 0.5f) * (360f / SealInnerFragments);
                float half = (360f / SealInnerFragments) * 0.5f - 2.2f;
                float rIn = 0.115f, rOut = 0.535f;
                Vector2 dir = new Vector2(Mathf.Cos(mid * Mathf.Deg2Rad), Mathf.Sin(mid * Mathf.Deg2Rad));
                Vector2 pivot = dir * ((rIn + rOut) * 0.5f);
                Mesh mesh = ProceduralMeshes.CreateRingSector(rIn, rOut, mid - half, mid + half, 0.046f, 14, pivot);
                GameObject go = new GameObject("SealInner_" + i);
                go.transform.SetParent(sealRoot, false);
                go.transform.localPosition = new Vector3(pivot.x, pivot.y, -0.014f);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                Material mat = NewMat(C(42, 60, 56), 0.45f, 0.50f, ember * 0.22f, 1f);
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                sealShards[idx] = go.transform;
                sealShardHome[idx] = go.transform.localPosition;
                sealShardHomeRot[idx] = Quaternion.identity;
                sealShardMats[idx] = mat;
                sealShardBaseEmit[idx] = ember * 0.22f;
                idx++;
            }

            // central bronze hub
            sealCoreMat = NewMat(C(196, 152, 78), 0.50f, 0.60f, C(126, 82, 28) * 0.55f, 1f);
            GameObject coreGo = Prim(PrimitiveType.Cylinder, "SealCore", sealRoot, SealCenter + new Vector3(0f, 0f, -0.050f),
                new Vector3(0.17f, 0.022f, 0.17f), sealCoreMat, new Vector3(90f, 0f, 0f));
            sealCore = coreGo.transform;
            sealCoreHome = sealCore.localPosition;

            // expanding shockwave ring (transparent, faces the camera)
            GameObject shockGo = new GameObject("SealShock");
            shockGo.transform.SetParent(sealRoot, false);
            shockGo.transform.localPosition = new Vector3(0f, 0f, -0.035f);
            shockGo.AddComponent<MeshFilter>().sharedMesh = ProceduralMeshes.CreateFlatRing(0.84f, 1.0f, 72);
            sealShockRenderer = shockGo.AddComponent<MeshRenderer>();
            sealShockMat = NewTransparent(transparentMaterial, C(255, 222, 150, 0f));
            sealShockRenderer.sharedMaterial = sealShockMat;
            sealShockRenderer.shadowCastingMode = ShadowCastingMode.Off;
            sealShockRenderer.receiveShadows = false;
            sealShock = shockGo.transform;
            shockGo.SetActive(false);

            // sparks (pooled emissive spheres)
            sealSparkMat = NewMat(C(255, 216, 144), 0f, 0.3f, C(255, 190, 92), 2.6f);
            sealSparks = new Transform[SealSparkCount];
            sealSparkVel = new Vector3[SealSparkCount];
            sealSparkLife = new float[SealSparkCount];
            for (int i = 0; i < SealSparkCount; i++)
            {
                GameObject sp = Prim(PrimitiveType.Sphere, "SealSpark_" + i, fx, SealCenter, Vector3.one * 0.02f, sealSparkMat);
                sp.SetActive(false);
                sealSparks[i] = sp.transform;
            }

            // radial light rays (thin emissive bars)
            sealRayMat = NewMat(C(255, 228, 168), 0f, 0.2f, C(255, 196, 104), 2.4f);
            sealRays = new Transform[SealRayCount];
            for (int i = 0; i < SealRayCount; i++)
            {
                GameObject ray = Prim(PrimitiveType.Cube, "SealRay_" + i, fx, SealCenter, new Vector3(0.02f, 0.3f, 0.02f), sealRayMat);
                ray.transform.rotation = Quaternion.Euler(0f, 0f, i * (360f / SealRayCount));
                ray.SetActive(false);
                sealRays[i] = ray.transform;
            }

            sealLight = MakePointLight("SealBurstLight", fx, SealCenter + new Vector3(0f, 0f, -0.55f), C(255, 208, 132), 0f, 11.0f);
            sealBuilt = true;
        }

        private void TriggerSealBreak()
        {
            if (!sealBuilt || sealBroken) return;
            sealBroken = true;
            sealBurstStarted = false;
            sealBreakAt = Time.unscaledTime;
            sealRoot.localRotation = Quaternion.identity;
            sealRoot.localScale = Vector3.one;
            sealRoot.localPosition = Vector3.zero;

            for (int i = 0; i < sealShards.Length; i++)
            {
                bool ring = i < SealRingFragments;
                int local = ring ? i : i - SealRingFragments;
                float mid = ring
                    ? (local + 0.5f) * (360f / SealRingFragments)
                    : (local + 0.5f) * (360f / SealInnerFragments);
                float a = mid * Mathf.Deg2Rad;
                Vector2 radial = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                float outSpeed = ring ? UnityEngine.Random.Range(2.3f, 3.4f) : UnityEngine.Random.Range(1.2f, 2.2f);
                float towardCam = ring ? UnityEngine.Random.Range(0.2f, 1.5f) : UnityEngine.Random.Range(1.2f, 2.4f);
                sealShardVel[i] = new Vector3(radial.x * outSpeed, radial.y * outSpeed + UnityEngine.Random.Range(0.2f, 1.1f), -towardCam);
                sealShardSpin[i] = new Vector3(UnityEngine.Random.Range(-420f, 420f), UnityEngine.Random.Range(-420f, 420f), UnityEngine.Random.Range(-540f, 540f));
            }
            sealCoreVel = new Vector3(UnityEngine.Random.Range(-0.35f, 0.35f), UnityEngine.Random.Range(0.45f, 0.9f), -3.1f);
            sealCoreSpin = new Vector3(340f, 430f, 110f);

            for (int i = 0; i < SealSparkCount; i++)
            {
                float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float sp = UnityEngine.Random.Range(1.2f, 4.2f);
                sealSparkVel[i] = new Vector3(Mathf.Cos(ang) * sp, Mathf.Sin(ang) * sp + UnityEngine.Random.Range(0f, 1.4f), UnityEngine.Random.Range(-1.0f, -3.2f));
                sealSparkLife[i] = UnityEngine.Random.Range(0.65f, 1.35f);
                sealSparks[i].position = SealCenter + new Vector3(0f, 0f, -0.06f);
                sealSparks[i].localScale = Vector3.one * (0.016f + (i % 5) * 0.005f);
                sealSparks[i].gameObject.SetActive(false);
            }
            // shockwave, sparks and rays stay pooled until SealBurstDelay has elapsed (UpdateSeal activates them)
        }

        private void ResetSeal()
        {
            sealBroken = false;
            sealBurstStarted = false;
            sealBreakAt = -1f;
            gateGlow = 0f;
            if (!sealBuilt) return;
            if (sealRoot != null)
            {
                sealRoot.localRotation = Quaternion.identity;
                sealRoot.localScale = Vector3.one;
                sealRoot.localPosition = Vector3.zero;
            }
            for (int i = 0; i < sealShards.Length; i++)
            {
                Transform t = sealShards[i];
                if (t == null) continue;
                t.localPosition = sealShardHome[i];
                t.localRotation = sealShardHomeRot[i];
                t.localScale = Vector3.one;
                t.gameObject.SetActive(true);
                sealShardMats[i].SetColor("_EmissionColor", sealShardBaseEmit[i]);
            }
            if (sealCore != null)
            {
                sealCore.localPosition = sealCoreHome;
                sealCore.localRotation = Quaternion.identity;
                sealCore.localScale = new Vector3(0.17f, 0.022f, 0.17f);
                sealCore.gameObject.SetActive(true);
                sealCoreMat.SetColor("_EmissionColor", C(126, 82, 28) * 0.55f);
            }
            for (int i = 0; i < sealSparks.Length; i++) if (sealSparks[i] != null) sealSparks[i].gameObject.SetActive(false);
            for (int i = 0; i < sealRays.Length; i++) if (sealRays[i] != null) sealRays[i].gameObject.SetActive(false);
            if (sealShock != null) sealShock.gameObject.SetActive(false);
            if (sealShockMat != null) SetTransparentColor(sealShockMat, C(255, 222, 150, 0f));
            if (sealLight != null) sealLight.intensity = 0f;
        }

        /// <summary>Animates the intact seal wobble, or the one-time shatter (fragments, sparks, rays, shockwave, light).</summary>
        private void UpdateSeal(float dt)
        {
            if (!sealBuilt) return;
            if (!sealBroken)
            {
                if (sealRoot != null) sealRoot.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 0.35f) * 3.5f);
                return;
            }
            float t = Mathf.Max(0f, Time.unscaledTime - sealBreakAt);
            float te = t - SealBurstDelay;
            if (te < 0f)
            {
                // charging: the seal shudders while the ram awakens and the chains tear
                if (sealRoot != null)
                {
                    float amp = 0.010f * Mathf.Clamp01(t / SealBurstDelay);
                    sealRoot.localPosition = new Vector3(Mathf.Sin(t * 97f) * amp, Mathf.Sin(t * 121f + 1f) * amp * 0.7f, 0f);
                }
                return;
            }
            if (!sealBurstStarted)
            {
                sealBurstStarted = true;
                if (sealRoot != null) sealRoot.localPosition = Vector3.zero;
                for (int i = 0; i < SealSparkCount; i++)
                {
                    if (sealSparks[i] == null) continue;
                    sealSparks[i].position = SealCenter + new Vector3(0f, 0f, -0.06f);
                    sealSparks[i].localScale = Vector3.one * (0.016f + (i % 5) * 0.005f);
                    sealSparks[i].gameObject.SetActive(true);
                }
                if (sealShock != null) sealShock.gameObject.SetActive(true);
                for (int i = 0; i < SealRayCount; i++) if (sealRays[i] != null) sealRays[i].gameObject.SetActive(true);
                // shards flash white-hot the instant the seal gives way
                for (int i = 0; i < sealShards.Length; i++)
                    if (sealShardMats[i] != null) sealShardMats[i].SetColor("_EmissionColor", C(255, 198, 100) * 2.1f);
                if (sealCoreMat != null) sealCoreMat.SetColor("_EmissionColor", C(255, 208, 120) * 2.1f);
            }
            t = te;
            Vector3 center = SealCenter;

            // fragments: ballistic flight + tumble + ember fade, then shrink out
            for (int i = 0; i < sealShards.Length; i++)
            {
                Transform sh = sealShards[i];
                if (sh == null || !sh.gameObject.activeSelf) continue;
                Vector3 p = sealShardHome[i] + sealShardVel[i] * t + Vector3.down * (2.1f * t * t);
                sh.localPosition = p;
                Vector3 sp = sealShardSpin[i];
                sh.localRotation = sealShardHomeRot[i] * Quaternion.Euler(sp.x * t, sp.y * t, sp.z * t);
                float fade = Mathf.Clamp01(t / 1.05f);
                sealShardMats[i].SetColor("_EmissionColor", Color.Lerp(C(255, 198, 100) * 2.1f, sealShardBaseEmit[i], fade));
                float s = t > 1.0f ? Mathf.Clamp01(1f - (t - 1.0f) / 0.35f) : 1f;
                if (s <= 0.001f) { sh.gameObject.SetActive(false); continue; }
                sh.localScale = Vector3.one * s;
            }

            // central hub flies toward the viewer
            if (sealCore != null && sealCore.gameObject.activeSelf)
            {
                sealCore.localPosition = sealCoreHome + sealCoreVel * t + Vector3.down * (2.0f * t * t);
                Vector3 cs = sealCoreSpin;
                sealCore.localRotation = Quaternion.Euler(cs.x * t, cs.y * t, cs.z * t);
                float csScale = t > 0.85f ? Mathf.Clamp01(1f - (t - 0.85f) / 0.3f) : 1f;
                if (csScale <= 0.001f) sealCore.gameObject.SetActive(false);
                else
                {
                    sealCore.localScale = new Vector3(0.17f, 0.022f, 0.17f) * csScale;
                    sealCoreMat.SetColor("_EmissionColor", Color.Lerp(C(255, 208, 120) * 2.1f, C(126, 82, 28) * 0.55f, Mathf.Clamp01(t / 1.0f)));
                }
            }

            // sparks
            for (int i = 0; i < SealSparkCount; i++)
            {
                Transform sp = sealSparks[i];
                if (sp == null || !sp.gameObject.activeSelf) continue;
                float life = sealSparkLife[i];
                if (t >= life) { sp.gameObject.SetActive(false); continue; }
                float u = t / life;
                Vector3 p = center + new Vector3(0f, 0f, -0.06f) + sealSparkVel[i] * t + Vector3.down * (1.75f * t * t);
                sp.position = p;
                float baseSize = 0.016f + (i % 5) * 0.005f;
                sp.localScale = Vector3.one * (baseSize * (1f - u * u));
            }

            // shockwave ring
            if (sealShock != null && sealShock.gameObject.activeSelf)
            {
                float u = t / 0.72f;
                if (u >= 1f) sealShock.gameObject.SetActive(false);
                else
                {
                    float s = Mathf.Lerp(0.30f, 5.6f, 1f - Mathf.Pow(1f - u, 3f));
                    sealShock.localScale = new Vector3(s, s, 1f);
                    Color sc = C(255, 224, 156, 0.85f * Mathf.Pow(1f - u, 1.6f));
                    SetTransparentColor(sealShockMat, sc);
                }
            }

            // radial light rays
            for (int i = 0; i < SealRayCount; i++)
            {
                Transform ray = sealRays[i];
                if (ray == null || !ray.gameObject.activeSelf) continue;
                if (t > 0.82f) { ray.gameObject.SetActive(false); continue; }
                float ang = i * (360f / SealRayCount);
                float a = ang * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                float baseLen = (i % 2 == 0 ? 1.15f : 0.78f) * 1.75f;
                float grow = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.16f));
                float fadeOut = Mathf.Clamp01(1f - (t - 0.46f) / 0.34f);
                float len = baseLen * grow * (0.35f + 0.65f * fadeOut);
                float width = 0.030f * fadeOut * grow;
                if (width <= 0.0005f) { ray.gameObject.SetActive(false); continue; }
                ray.position = center + dir * (0.36f + len * 0.5f) + new Vector3(0f, 0f, -0.09f);
                ray.rotation = Quaternion.Euler(0f, 0f, ang);
                ray.localScale = new Vector3(width, len, width);
            }

            if (sealLight != null)
            {
                sealLight.intensity = 8.0f * Mathf.Exp(-t * 3.4f) + 1.0f * Mathf.Exp(-t * 1.1f);
            }
        }

        // ================================================================== RAM CHAINS + AWAKENING + EYE BEAMS
        private Vector3 RamPoint(float nx, float ny, float nz)
        {
            return RamBasePos + new Vector3(nx * BustHeight, ny * BustHeight, nz * BustHeight);
        }

        private void RegisterChainPiece(Transform tf, Vector3 home, Quaternion rot, Vector3 baseScale, float breakAt)
        {
            Vector3 radial = new Vector3(home.x - RamBasePos.x, 0f, home.z - (RamBasePos.z - 0.06f));
            if (radial.sqrMagnitude < 1e-5f) radial = Vector3.back;
            radial.Normalize();
            float rr = (float)chainRng.NextDouble();
            float sp = 0.8f + rr * 1.7f;
            Vector3 vel = radial * sp
                        + new Vector3(((float)chainRng.NextDouble() - 0.5f) * 1.8f, 0.35f + (float)chainRng.NextDouble() * 1.5f, -0.9f - (float)chainRng.NextDouble() * 1.9f);
            Vector3 spin = new Vector3(((float)chainRng.NextDouble() - 0.5f) * 880f, ((float)chainRng.NextDouble() - 0.5f) * 880f, ((float)chainRng.NextDouble() - 0.5f) * 880f);
            chainPieces.Add(tf);
            chainPieceHome.Add(home);
            chainPieceHomeRot.Add(rot);
            chainPieceBaseScale.Add(baseScale);
            chainPieceVel.Add(vel);
            chainPieceSpin.Add(spin);
            chainPieceBreakAt.Add(breakAt);
            chainPieceBroken.Add(false);
        }

        private void AddChainLink(string name, Vector3 pos, Quaternion rot, float breakAt)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(chainRoot, false);
            go.transform.position = pos;
            go.transform.rotation = rot;
            go.transform.localScale = Vector3.one;
            go.AddComponent<MeshFilter>().sharedMesh = chainLinkMesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = chainMat;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
            RegisterChainPiece(go.transform, pos, rot, Vector3.one, breakAt);
        }

        private void AddChainPrimitivePiece(string name, PrimitiveType type, Vector3 pos, Quaternion rot, Vector3 scale, float breakAt, Mesh overrideMesh = null, Material mat = null)
        {
            GameObject go;
            if (overrideMesh != null)
            {
                go = new GameObject(name);
                go.AddComponent<MeshFilter>().sharedMesh = overrideMesh;
            }
            else
            {
                go = GameObject.CreatePrimitive(type);
                Collider col = go.GetComponent<Collider>();
                if (col != null) Destroy(col);
            }
            go.transform.SetParent(chainRoot, false);
            go.transform.position = pos;
            go.transform.rotation = rot;
            go.transform.localScale = scale;
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr == null) mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat != null ? mat : chainMat;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
            RegisterChainPiece(go.transform, pos, rot, scale, breakAt);
        }

        /// <summary>Closed chain loop tightly hugging one cross-section of the ram bust (tilted ellipse, real interlocking links).</summary>
        private void AddChainLoop(Vector3 center, float rx, float rz, float tiltXDeg, float tiltZDeg, float pitch)
        {
            Quaternion tilt = Quaternion.Euler(tiltXDeg, 0f, tiltZDeg);
            const int samples = 360;
            Vector3[] pts = new Vector3[samples + 1];
            float[] cum = new float[samples + 1];
            for (int i = 0; i <= samples; i++)
            {
                float th = i * Mathf.PI * 2f / samples;
                Vector3 p = center + tilt * new Vector3(Mathf.Cos(th) * rx, 0f, Mathf.Sin(th) * rz);
                pts[i] = p;
                cum[i] = i == 0 ? 0f : cum[i - 1] + Vector3.Distance(pts[i - 1], p);
            }
            float total = cum[samples];
            int count = Mathf.Max(10, Mathf.RoundToInt(total / pitch));
            for (int k = 0; k < count; k++)
            {
                float sArc = k * total / count;
                int idx = 0;
                while (idx < samples - 1 && cum[idx + 1] < sArc) idx++;
                float seg = Mathf.InverseLerp(cum[idx], cum[idx + 1], sArc);
                Vector3 p = Vector3.Lerp(pts[idx], pts[idx + 1], seg);
                Vector3 T = (pts[idx + 1] - pts[idx]).normalized;
                Vector3 N0 = tilt * Vector3.up;
                Vector3 N = (N0 - T * Vector3.Dot(N0, T)).normalized;
                Vector3 B = Vector3.Cross(T, N).normalized;
                Quaternion rot = (k % 2 == 0) ? Quaternion.LookRotation(B, N) : Quaternion.LookRotation(-N, B);
                Vector3 world = RamPoint(p.x, p.y, p.z);
                float ripple = Mathf.Clamp01(Vector3.Distance(world, chainKnot) / 0.95f);
                float breakAt = ChainTearTime + ripple * 0.15f;
                AddChainLink("ChainLink_" + chainPieces.Count, world, rot, breakAt);
            }
        }

        /// <summary>Open chain strap over the front of the bust following a Catmull-Rom path through normalized control points.</summary>
        private void AddChainStrap(string name, Vector3[] ctrl, float pitch)
        {
            List<Vector3> pts = new List<Vector3>();
            for (int i = 0; i < ctrl.Length - 1; i++)
            {
                Vector3 p0 = ctrl[Mathf.Max(0, i - 1)], p1 = ctrl[i], p2 = ctrl[i + 1], p3 = ctrl[Mathf.Min(ctrl.Length - 1, i + 2)];
                for (int k = 0; k < 20; k++)
                {
                    float t = k / 20f;
                    float t2 = t * t, t3 = t2 * t;
                    Vector3 q = 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
                    pts.Add(RamPoint(q.x, q.y, q.z));
                }
            }
            Vector3 last = ctrl[ctrl.Length - 1];
            pts.Add(RamPoint(last.x, last.y, last.z));

            float total = 0f;
            for (int i = 1; i < pts.Count; i++) total += Vector3.Distance(pts[i - 1], pts[i]);
            int count = Mathf.Max(4, Mathf.RoundToInt(total / pitch));
            Vector3 strapN = new Vector3(0f, 0.16f, -1f).normalized;
            for (int k = 0; k < count; k++)
            {
                float sArc = (k + 0.5f) * total / count;
                int idx = 0; float acc = 0f;
                while (idx < pts.Count - 2 && acc + Vector3.Distance(pts[idx], pts[idx + 1]) < sArc)
                {
                    acc += Vector3.Distance(pts[idx], pts[idx + 1]);
                    idx++;
                }
                float segLen = Mathf.Max(1e-5f, Vector3.Distance(pts[idx], pts[idx + 1]));
                Vector3 p = Vector3.Lerp(pts[idx], pts[idx + 1], Mathf.Clamp01((sArc - acc) / segLen));
                Vector3 T = (pts[idx + 1] - pts[idx]).normalized;
                Vector3 N = (strapN - T * Vector3.Dot(strapN, T)).normalized;
                Vector3 B = Vector3.Cross(T, N).normalized;
                Quaternion rot = (k % 2 == 0) ? Quaternion.LookRotation(B, N) : Quaternion.LookRotation(-N, B);
                float ripple = Mathf.Clamp01(Vector3.Distance(p, chainKnot) / 0.62f);
                AddChainLink(name + "_" + k, p, rot, ChainTearTime + ripple * 0.10f);
            }
        }

        private void AddBeamCylinder(Transform parent, string name, float radius, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0f, EyeBeamLength * 0.5f);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(radius, EyeBeamLength * 0.5f, radius);
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        /// <summary>Builds the chains binding the ram bust, the glowing eyes and the two light beams (all self-made geometry).</summary>
        private void BuildRamBinding(Transform fx)
        {
            chainKnot = RamPoint(0f, 0.575f, -0.262f);

            chainBaseEmission = C(118, 88, 46) * 0.32f;
            chainMat = NewMat(C(92, 98, 106), 0.74f, 0.54f, chainBaseEmission, 1f);
            chainLinkMesh = ProceduralMeshes.CreateChainLink(0.088f, 0.054f, 0.0090f);

            GameObject rootGo = new GameObject("RamChains");
            rootGo.transform.SetParent(fx, false);
            chainRoot = rootGo.transform;
            chainPieces.Clear(); chainPieceHome.Clear(); chainPieceHomeRot.Clear(); chainPieceBaseScale.Clear();
            chainPieceVel.Clear(); chainPieceSpin.Clear(); chainPieceBreakAt.Clear(); chainPieceBroken.Clear();

            // five binding loops: neck (x2), brow/forehead, muzzle and a big hoop cinching both curled horns
            AddChainLoop(new Vector3(0f, 0.270f, 0.135f), 0.218f, 0.118f, 0f, 2f, 0.056f);
            AddChainLoop(new Vector3(0f, 0.420f, 0.135f), 0.232f, 0.116f, 0f, -4f, 0.056f);
            AddChainLoop(new Vector3(0f, 0.840f, 0.085f), 0.205f, 0.126f, -8f, 0f, 0.056f);
            AddChainLoop(new Vector3(0f, 0.575f, -0.125f), 0.100f, 0.106f, 8f, 0f, 0.056f);
            AddChainLoop(new Vector3(0f, 0.605f, 0.000f), 0.452f, 0.242f, 0f, -5f, 0.060f);

            // two crossed straps over the face; they meet right in front of the muzzle where the eye beams strike
            Vector3[] x1 =
            {
                new Vector3(-0.170f, 0.765f,  0.000f),
                new Vector3(-0.108f, 0.695f, -0.098f),
                new Vector3( 0.000f, 0.572f, -0.246f),
                new Vector3( 0.102f, 0.492f, -0.196f),
                new Vector3( 0.200f, 0.425f, -0.005f),
            };
            Vector3[] x2 = new Vector3[5];
            for (int i = 0; i < 5; i++) x2[i] = new Vector3(-x1[i].x, x1[i].y, x1[i].z);
            AddChainStrap("Cross_A", x1, 0.058f);
            AddChainStrap("Cross_B", x2, 0.058f);

            // heavy bronze padlock on the chest: body + shackle arc, both fly off with the chains
            lockMat = NewMat(C(168, 126, 62), 0.66f, 0.58f, lockBaseEmission, 1f);
            AddChainPrimitivePiece("ChainLockBody", PrimitiveType.Cube, RamPoint(0f, 0.372f, 0.034f), Quaternion.Euler(0f, 0f, -5f),
                new Vector3(0.165f, 0.175f, 0.075f), ChainTearTime + 0.06f, null, lockMat);
            Mesh shackle = ProceduralMeshes.CreateFlatRing(0.62f, 1.0f, 22);
            AddChainPrimitivePiece("ChainLockShackle", PrimitiveType.Cube, RamPoint(0f, 0.492f, 0.030f), Quaternion.Euler(0f, 0f, 0f),
                new Vector3(0.126f, 0.126f, 1f), ChainTearTime + 0.06f, shackle, lockMat);

            // ---- dormant bronze eye orbs (on the closed lids of the ram)
            Material eyeMat = NewMat(C(74, 48, 28), 0.25f, 0.55f, eyeDormantEmit, 1f);
            for (int side = 0; side < 2; side++)
            {
                float sx = side == 0 ? -1f : 1f;
                Vector3 e = RamPoint(sx * EyeN.x, EyeN.y, EyeNZ);
                GameObject orb = Prim(PrimitiveType.Sphere, "RamEye_" + side, fx, e, new Vector3(0.058f, 0.040f, 0.046f), eyeMat, new Vector3(0f, sx * 20f, 0f));
                eyeGlow[side] = orb.transform;
                eyeMats[side] = eyeMat;
                eyeBeamOrigin[side] = e + new Vector3(sx * 0.010f, 0f, -0.020f);
            }

            // ---- twin light beams fired from the eyes, converging on the chains in front of the muzzle
            eyeBeamCoreMat = NewMat(C(255, 246, 220), 0f, 0.2f, C(255, 214, 130) * 3.2f, 1f);
            eyeBeamGlowMat = NewTransparent(transparentMaterial, C(255, 208, 124, 0.0f));
            for (int side = 0; side < 2; side++)
            {
                Vector3 o = eyeBeamOrigin[side];
                Vector3 dir = (chainKnot - o).normalized;
                eyeBeamDir[side] = dir;
                GameObject root = new GameObject("RamEyeBeam_" + side);
                root.transform.SetParent(fx, false);
                root.transform.position = o;
                root.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
                AddBeamCylinder(root.transform, "Core", 0.017f, eyeBeamCoreMat);
                AddBeamCylinder(root.transform, "Glow", 0.086f, eyeBeamGlowMat);
                root.SetActive(false);
                eyeBeams[side] = root.transform;
            }

            eyeLight = MakePointLight("RamEyeLight", fx, RamPoint(0f, 0.64f, -0.42f), C(255, 214, 138), 0f, 7.5f);
            chainBurstLight = MakePointLight("ChainBurstLight", fx, chainKnot + new Vector3(0f, 0f, -0.30f), C(255, 222, 156), 0f, 9.5f);

            // ---- pooled sparks at the knot where the beams sever the chains
            chainSparkMat = NewMat(C(255, 226, 150), 0f, 0.3f, C(255, 184, 84), 2.8f);
            chainSparks = new Transform[ChainSparkCount];
            chainSparkVel = new Vector3[ChainSparkCount];
            chainSparkLife = new float[ChainSparkCount];
            System.Random srng = new System.Random(4417);
            for (int i = 0; i < ChainSparkCount; i++)
            {
                GameObject sp = Prim(PrimitiveType.Sphere, "ChainSpark_" + i, fx, chainKnot, Vector3.one * 0.022f, chainSparkMat);
                sp.SetActive(false);
                chainSparks[i] = sp.transform;
                float ang = (float)(srng.NextDouble() * Mathf.PI * 2f);
                float spd = 1.0f + (float)srng.NextDouble() * 3.2f;
                chainSparkVel[i] = new Vector3(Mathf.Cos(ang) * spd, Mathf.Sin(ang) * spd * 0.8f + 0.5f, -0.6f - (float)srng.NextDouble() * 2.4f);
                chainSparkLife[i] = 0.45f + (float)srng.NextDouble() * 0.55f;
            }
            chainSparksActive = false;
        }

        private void ResetChains()
        {
            chainSparksActive = false;
            if (ramBustTf != null)
            {
                ramBustTf.position = ramBustHomePos;
                ramBustTf.rotation = ramBustHomeRot;
            }
            if (ramBustMat != null) ramBustMat.SetColor("_EmissionColor", ramBustBaseEmission);
            for (int i = 0; i < chainPieces.Count; i++)
            {
                Transform tf = chainPieces[i];
                if (tf == null) continue;
                tf.position = chainPieceHome[i];
                tf.rotation = chainPieceHomeRot[i];
                tf.localScale = chainPieceBaseScale[i];
                if (!tf.gameObject.activeSelf) tf.gameObject.SetActive(true);
                chainPieceBroken[i] = false;
            }
            if (chainMat != null) chainMat.SetColor("_EmissionColor", chainBaseEmission);
            if (lockMat != null) lockMat.SetColor("_EmissionColor", lockBaseEmission);
            for (int s = 0; s < 2; s++)
            {
                if (eyeMats[s] != null) eyeMats[s].SetColor("_EmissionColor", eyeDormantEmit);
                if (eyeBeams[s] != null) eyeBeams[s].gameObject.SetActive(false);
            }
            if (eyeBeamGlowMat != null) SetTransparentColor(eyeBeamGlowMat, C(255, 208, 124, 0f));
            if (eyeLight != null) eyeLight.intensity = 0f;
            if (chainBurstLight != null) chainBurstLight.intensity = 0f;
            if (chainSparks != null)
                for (int i = 0; i < chainSparks.Length; i++) if (chainSparks[i] != null) chainSparks[i].gameObject.SetActive(false);
        }

        private int ChainBrokenCount()
        {
            int n = 0;
            for (int i = 0; i < chainPieceBroken.Count; i++) if (chainPieceBroken[i]) n++;
            return n;
        }

        /// <summary>
        /// Unlock sequence side-show: the ram awakens (glow, tremble, eye orbs blazing), fires twin light beams that
        /// cut the chains from the muzzle outwards, and every link bursts away in a ripple. Called every frame.
        /// </summary>
        private void UpdateChains(float dt)
        {
            if (chainRoot == null) return;
            float t = sealBreakAt >= 0f ? Time.unscaledTime - sealBreakAt : -1f;
            if (t < 0f || !(phase == Phase.Unlocking || phase == Phase.Won)) return;

            // ---- awakening: eyes ignite, ram glows & trembles / rises a little
            float blaze = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.24f));
            float sustain = 1f - 0.28f * Mathf.Clamp01((t - 1.3f) / 1.6f);
            float flicker = 0.93f + 0.07f * Mathf.Sin(t * 34f);
            Color eyeHot = Color.Lerp(C(255, 120, 40) * 1.2f, C(255, 244, 204) * 4.2f, blaze) * (flicker * sustain);
            if (eyeMats[0] != null) eyeMats[0].SetColor("_EmissionColor", eyeHot);
            if (eyeMats[1] != null) eyeMats[1].SetColor("_EmissionColor", eyeHot);
            if (eyeLight != null) eyeLight.intensity = (0.35f + 2.6f * blaze) * flicker * sustain;
            if (ramBustMat != null)
            {
                Color baseE = ramBustBaseEmission;
                Color hot = C(255, 214, 140) * (0.62f * blaze * sustain);
                ramBustMat.SetColor("_EmissionColor", Color.Lerp(baseE, hot, blaze));
            }
            if (ramBustTf != null)
            {
                float tremble = 0.012f * blaze * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.15f) / 0.65f)));
                float rise = 0.035f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.18f) / 0.35f));
                ramBustTf.position = ramBustHomePos + new Vector3(
                    Mathf.Sin(t * 88f) * tremble,
                    rise + Mathf.Sin(t * 112f + 0.6f) * tremble,
                    Mathf.Cos(t * 79f) * tremble * 0.6f);
            }

            // ---- twin eye beams: grow from the eyes, hold, then fade
            float beamIn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ChainBeamStart, ChainBeamStart + 0.10f, t));
            float beamOut = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ChainBeamEnd - 0.35f, ChainBeamEnd, t));
            float beamU = beamIn * beamOut;
            bool beamOn = t >= ChainBeamStart && t <= ChainBeamEnd && beamU > 0.01f;
            Vector3 ramShift = ramBustTf != null ? ramBustTf.position - ramBustHomePos : Vector3.zero;
            for (int side = 0; side < 2; side++)
            {
                if (eyeBeams[side] == null) continue;
                if (eyeBeams[side].gameObject.activeSelf != beamOn) eyeBeams[side].gameObject.SetActive(beamOn);
                if (!beamOn) continue;
                eyeBeams[side].position = eyeBeamOrigin[side] + ramShift;
                float thick = 0.78f + 0.30f * Mathf.Sin(t * 46f + side * 1.7f);
                eyeBeams[side].localScale = new Vector3(thick, thick, 0.12f + 0.88f * beamU);
            }
            if (eyeBeamGlowMat != null) SetTransparentColor(eyeBeamGlowMat, C(255, 204, 118, 0.34f * beamU * flicker));
            if (eyeBeamCoreMat != null)
            {
                float coreFade = Mathf.Clamp01(1f - (t - (ChainBeamEnd - 0.32f)) / 0.32f);
                eyeBeamCoreMat.SetColor("_EmissionColor", C(255, 222, 148) * ((3.0f + 1.2f * Mathf.Sin(t * 50f)) * coreFade));
            }

            // ---- chain glow heats up, then returns to base once the burst is over
            float heat = Mathf.Clamp01((t - 0.05f) / 0.26f);
            Color linkEmit = Color.Lerp(chainBaseEmission, C(255, 190, 96) * 2.1f, heat * (0.86f + 0.14f * Mathf.Sin(t * 30f)));
            if (t > 2.3f) linkEmit = Color.Lerp(linkEmit, chainBaseEmission, Mathf.Clamp01((t - 2.3f) / 1.0f));
            if (chainMat != null) chainMat.SetColor("_EmissionColor", linkEmit);
            if (lockMat != null) lockMat.SetColor("_EmissionColor", Color.Lerp(lockBaseEmission, C(255, 200, 110) * 2.0f, heat));

            // ---- links: rattle before the cut, then ballistic tumble away and shrink out
            for (int i = 0; i < chainPieces.Count; i++)
            {
                Transform tf = chainPieces[i];
                if (tf == null) continue;
                if (!chainPieceBroken[i])
                {
                    if (t < chainPieceBreakAt[i])
                    {
                        float rattle = 0.0035f * (0.25f + heat);
                        tf.position = chainPieceHome[i] + new Vector3(Mathf.Sin(t * 71f + i) * rattle, Mathf.Cos(t * 83f + i * 0.7f) * rattle, 0f);
                        continue;
                    }
                    chainPieceBroken[i] = true;
                    tf.position = chainPieceHome[i];
                }
                float bt = Mathf.Max(0f, t - chainPieceBreakAt[i]);
                Vector3 vel = chainPieceVel[i];
                tf.position = chainPieceHome[i] + vel * bt + Vector3.down * (0.5f * ChainGravity * bt * bt);
                Vector3 spin = chainPieceSpin[i];
                tf.rotation = chainPieceHomeRot[i] * Quaternion.Euler(spin.x * bt, spin.y * bt, spin.z * bt);
                float s = bt > 0.95f ? Mathf.Clamp01(1f - (bt - 0.95f) / 0.30f) : 1f;
                if (s <= 0.001f) { if (tf.gameObject.activeSelf) tf.gameObject.SetActive(false); continue; }
                tf.localScale = chainPieceBaseScale[i] * s;
            }

            // ---- sparks at the knot
            float tearTau = t - ChainTearTime;
            if (tearTau >= 0f && !chainSparksActive)
            {
                chainSparksActive = true;
                if (chainSparks != null)
                {
                    for (int i = 0; i < chainSparks.Length; i++)
                    {
                        if (chainSparks[i] == null) continue;
                        chainSparks[i].position = chainKnot;
                        chainSparks[i].localScale = Vector3.one * (0.016f + (i % 5) * 0.005f);
                        chainSparks[i].gameObject.SetActive(true);
                    }
                }
            }
            if (chainSparksActive && chainSparks != null)
            {
                for (int i = 0; i < chainSparks.Length; i++)
                {
                    Transform sp = chainSparks[i];
                    if (sp == null || !sp.gameObject.activeSelf) continue;
                    float life = chainSparkLife[i];
                    if (tearTau >= life) { sp.gameObject.SetActive(false); continue; }
                    float u = tearTau / life;
                    sp.position = chainKnot + chainSparkVel[i] * tearTau + Vector3.down * (0.5f * ChainGravity * 0.8f * tearTau * tearTau);
                    float baseSize = 0.016f + (i % 5) * 0.005f;
                    sp.localScale = Vector3.one * (baseSize * (1f - u * u));
                }
            }
            if (chainBurstLight != null)
            {
                float b = tearTau >= 0f ? Mathf.Exp(-tearTau * 6.5f) : 0f;
                chainBurstLight.intensity = 10f * b + 1.2f * blaze * sustain;
            }
        }

        /// <summary>Camera direction for the looming opening tableau, the pull-back into gameplay and the seal-break kick.</summary>
        private void UpdateCinematics(float dt)
        {
            if (cam == null) return;
            float now = Time.unscaledTime;

            // During the intro cinematic a dedicated camera is active and the main camera is off;
            // don't fight it. The hall camera takes over only after the 破 button starts the game.
            if (phase == Phase.Intro && introRoot != null && introRoot.gameObject.activeSelf)
            {
                return;
            }

            if (phase == Phase.Intro)
            {
                introPresence = Mathf.MoveTowards(introPresence, 1f, dt * 3f);
            }
            else
            {
                if (introBlendActive)
                {
                    float u = Mathf.Clamp01((now - introBlendStart) / IntroBlendDuration);
                    camBlend = Mathf.SmoothStep(0f, 1f, u);
                    if (u >= 1f) introBlendActive = false;
                }
                introPresence = Mathf.MoveTowards(introPresence, 0f, dt * 2.2f);
            }

            Vector3 pos, look;
            if (phase == Phase.Intro)
            {
                // slow breathing dolly: the three busts loom over the viewer
                pos = CamIntroPos + new Vector3(
                    Mathf.Sin(now * 0.21f) * 0.012f,
                    Mathf.Sin(now * 0.17f + 1.3f) * 0.006f,
                    Mathf.Sin(now * 0.13f) * 0.016f);
                look = CamIntroLook;
            }
            else
            {
                float b = camBlend;
                pos = Vector3.Lerp(CamIntroPos, CamGameplayPos, b) + Vector3.up * (Mathf.Sin(b * Mathf.PI) * 0.07f);
                look = Vector3.Lerp(CamIntroLook, CamGameplayLook, b);
            }

            float fov = 46f;
            if (sealBroken && sealBreakAt >= 0f)
            {
                float st = now - sealBreakAt;
                float amp = 0f;
                float kick = 0f;
                if (st >= 0f && st < 0.62f)
                {
                    float e = Mathf.Pow(1f - st / 0.62f, 2f);
                    amp += 0.020f * e;
                    kick += 4.2f * Mathf.Exp(-st * 8.5f);
                }
                float sb = st - SealBurstDelay;
                if (sb >= 0f && sb < 0.70f)
                {
                    float e = Mathf.Pow(1f - sb / 0.70f, 2f);
                    amp += 0.024f * e;
                    kick += 3.8f * Mathf.Exp(-sb * 7.5f);
                }
                if (amp > 0f)
                {
                    pos += new Vector3(Mathf.Sin(st * 76f) * amp, Mathf.Sin(st * 93f + 0.7f) * amp, 0f);
                    fov += kick;
                }
            }

            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.LookRotation(look - pos, Vector3.up);
            cam.fieldOfView = fov;

            // opening tableau lighting: darker ambience, hot low key, warm rims behind the three colossal busts
            RenderSettings.ambientLight = Color.Lerp(AmbientGameplay, AmbientIntro, introPresence);
            if (keyLight != null) keyLight.intensity = Mathf.Lerp(1.42f, 1.18f, introPresence);
            if (fillLight != null) fillLight.intensity = Mathf.Lerp(1.05f, 0.95f, introPresence);
            if (introKeyLight != null) introKeyLight.intensity = 1.10f * introPresence;
            for (int i = 0; i < introRimLights.Length; i++)
                if (introRimLights[i] != null) introRimLights[i].intensity = 1.35f * introPresence;
        }

        private Material NewBustMaterial(string texBaseRes, Color tint)
        {
            Material mat = NewMat(Color.white, 0.32f, 0.82f, tint * 0.16f, 1f);
            mat.SetColor("_Color", tint);
            Texture2D diff = Resources.Load<Texture2D>(texBaseRes + "_BaseColor");
            if (diff != null)
            {
                mat.mainTexture = diff;
                mat.SetTexture("_MainTex", diff);
            }
            Texture2D nrm = Resources.Load<Texture2D>(texBaseRes + "_Normal");
            if (nrm != null)
            {
                mat.SetTexture("_BumpMap", nrm);
                mat.EnableKeyword("_NORMALMAP");
                mat.SetFloat("_BumpScale", 1.25f);
            }
            Texture2D ms = Resources.Load<Texture2D>(texBaseRes + "_MetallicSmooth");
            if (ms != null)
            {
                mat.SetTexture("_MetallicGlossMap", ms);
                mat.EnableKeyword("_METALLICGLOSSMAP");
                // keep some diffuse warmth: pure metallic goes nearly black without a reflection probe
                mat.SetFloat("_Metallic", 0.32f);
                mat.SetFloat("_Glossiness", 0.88f);
            }
            return mat;
        }

        /// <summary>
        /// Builds one long fluted bust-column (the Hanoi peg): tiered base, fluted tapering shaft, gold mouldings,
        /// flared capital with volutes and abacus, then the horse/ram bust on top. Returns false if the bust
        /// resource is missing (caller then builds a plain stele fallback).
        /// </summary>
        private bool BuildBustColumn(int index, Transform parent, string modelRes, string texBaseRes, Color tint, Material goldMat, Material bronzeMat)
        {
            GameObject prefab = Resources.Load<GameObject>(modelRes);
            if (prefab == null) return false;

            float x = PegX[index];
            float z = PegWorldZ(index);
            Material mStoneDark = NewMat(C(27, 44, 48), 0.24f, 0.58f, Color.black, 0f);
            Material mShaft = NewMat(C(46, 64, 68), 0.26f, 0.54f, C(14, 28, 30), 0.8f);
            Material mInlay = NewMat(C(212, 172, 96), 0.42f, 0.62f, C(150, 108, 46) * 0.65f, 1f);

            // 1) compact tiered base  StageTop(0.10) .. ColumnBaseTop(0.38)
            float sb = StageTop;
            Prim(PrimitiveType.Cylinder, "ColBase1_" + index, parent, new Vector3(x, sb + 0.05f, z), new Vector3(0.92f, 0.05f, 0.92f), bronzeMat);
            Prim(PrimitiveType.Cylinder, "ColBase2_" + index, parent, new Vector3(x, sb + 0.14f, z), new Vector3(0.80f, 0.04f, 0.80f), mStoneDark);
            Prim(PrimitiveType.Cylinder, "ColBaseRing_" + index, parent, new Vector3(x, sb + 0.195f, z), new Vector3(0.74f, 0.015f, 0.74f), goldMat);
            Prim(PrimitiveType.Cylinder, "ColBase3_" + index, parent, new Vector3(x, sb + 0.2425f, z), new Vector3(0.67f, 0.0325f, 0.67f), mStoneDark);
            Prim(PrimitiveType.Cylinder, "ColBaseLip_" + index, parent, new Vector3(x, sb + 0.273f, z), new Vector3(0.72f, 0.007f, 0.72f), goldMat);

            // 2) long fluted shaft  0.38 .. 2.23  (procedural fluted mesh, 22 flutes)
            float shaftH = ColumnShaftTop - ColumnBaseTop;
            GameObject shaft = new GameObject("ColShaft_" + index);
            shaft.transform.SetParent(parent, false);
            shaft.transform.position = new Vector3(x, (ColumnBaseTop + ColumnShaftTop) * 0.5f, z);
            Mesh fm = ProceduralMeshes.CreateFlutedColumn(shaftH, ShaftRBottom, ShaftRTop, 22, 0.14f, 16);
            shaft.AddComponent<MeshFilter>().sharedMesh = fm;
            MeshRenderer smr = shaft.AddComponent<MeshRenderer>();
            smr.sharedMaterial = mShaft;
            smr.shadowCastingMode = ShadowCastingMode.On;
            smr.receiveShadows = true;

            // astragals + glowing rune bands on the shaft (kept inside the smallest ring bore radius 0.275)
            Prim(PrimitiveType.Cylinder, "ColBandLow_" + index, parent, new Vector3(x, ColumnBaseTop + 0.04f, z), new Vector3(0.45f, 0.04f, 0.45f), goldMat);
            Prim(PrimitiveType.Cylinder, "ColRunLow_" + index, parent, new Vector3(x, 1.20f, z), new Vector3(0.390f, 0.014f, 0.390f), mInlay);
            Prim(PrimitiveType.Cylinder, "ColRuneHigh_" + index, parent, new Vector3(x, 1.90f, z), new Vector3(0.366f, 0.015f, 0.366f), mInlay);
            Prim(PrimitiveType.Cylinder, "ColBandHigh_" + index, parent, new Vector3(x, ColumnShaftTop - 0.04f, z), new Vector3(0.42f, 0.04f, 0.42f), goldMat);

            // 3) capital: flared echinus + volutes + dark abacus with gold edges
            GameObject ech = new GameObject("ColEchinus_" + index);
            ech.transform.SetParent(parent, false);
            ech.transform.position = new Vector3(x, ColumnShaftTop + 0.06f, z);
            ech.AddComponent<MeshFilter>().sharedMesh = ProceduralMeshes.CreateLathe(0.175f, 0.300f, 0.12f, 32);
            MeshRenderer emr = ech.AddComponent<MeshRenderer>();
            emr.sharedMaterial = goldMat;
            emr.shadowCastingMode = ShadowCastingMode.On;
            emr.receiveShadows = true;
            Prim(PrimitiveType.Cylinder, "ColNeck_" + index, parent, new Vector3(x, ColumnShaftTop + 0.010f, z), new Vector3(0.41f, 0.012f, 0.41f), mInlay);
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Prim(PrimitiveType.Sphere, "ColVolute_" + index + "_" + sx + "_" + sz, parent,
                        new Vector3(x + 0.300f * sx, ColumnShaftTop + 0.122f, z + 0.390f * sz), new Vector3(0.11f, 0.11f, 0.11f), goldMat);
                }
            }
            Prim(PrimitiveType.Cube, "ColAbacus_" + index, parent, new Vector3(x, ColumnShaftTop + 0.165f, z), new Vector3(0.64f, 0.09f, 0.86f), mStoneDark);
            Prim(PrimitiveType.Cube, "ColAbacusTrimF_" + index, parent, new Vector3(x, ColumnShaftTop + 0.165f, z - 0.433f), new Vector3(0.66f, 0.092f, 0.018f), goldMat);
            Prim(PrimitiveType.Cube, "ColAbacusTrimB_" + index, parent, new Vector3(x, ColumnShaftTop + 0.165f, z + 0.433f), new Vector3(0.66f, 0.092f, 0.018f), goldMat);
            Prim(PrimitiveType.Cube, "ColAbacusTrimL_" + index, parent, new Vector3(x - 0.323f, ColumnShaftTop + 0.165f, z), new Vector3(0.018f, 0.092f, 0.88f), goldMat);
            Prim(PrimitiveType.Cube, "ColAbacusTrimR_" + index, parent, new Vector3(x + 0.323f, ColumnShaftTop + 0.165f, z), new Vector3(0.018f, 0.092f, 0.88f), goldMat);

            // 4) the bust itself, sitting on the abacus
            GameObject bust = Instantiate(prefab);
            if (bust == null) return false;
            bust.name = "Bust_" + index + "_" + prefab.name;
            bust.transform.SetParent(parent, false);
            bust.transform.position = new Vector3(x, ColumnAbacusTop + 0.003f, z);
            float yaw = index == 0 ? -7f : (index == 2 ? 7f : 0f);
            bust.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            bust.transform.localScale = Vector3.one * BustHeight;

            foreach (Collider col in bust.GetComponentsInChildren<Collider>(true))
            {
                col.enabled = false;
                Destroy(col);
            }
            Material mat = NewBustMaterial(texBaseRes, tint);
            if (index == 1)
            {
                ramBustTf = bust.transform;
                ramBustHomePos = bust.transform.position;
                ramBustHomeRot = bust.transform.rotation;
                ramBustMat = mat;
                ramBustBaseEmission = tint * 0.16f;
            }
            foreach (Renderer r in bust.GetComponentsInChildren<Renderer>(true))
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = true;
            }
            return true;
        }

        private void BuildWorld()
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = C(64, 80, 84);
            RenderSettings.fog = false;

            Transform mainRoot = new GameObject("HallScene").transform;
            mainRoot.SetParent(transform, false);
            mainSceneRoot = mainRoot;
            Transform env = new GameObject("Environment").transform;
            env.SetParent(mainRoot, false);
            Transform puzzle = new GameObject("Puzzle").transform;
            puzzle.SetParent(mainRoot, false);
            Transform fx = new GameObject("FX").transform;
            fx.SetParent(mainRoot, false);

            // ---------------- camera
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = C(6, 15, 18);
            cam.fieldOfView = 46f;
            cam.nearClipPlane = 0.04f;
            cam.farClipPlane = 60f;
            cam.transform.position = CamGameplayPos;
            cam.transform.LookAt(CamGameplayLook);
            camGo.AddComponent<AudioListener>();

            // ---------------- lights
            GameObject keyGo = new GameObject("Key Light");
            keyGo.transform.SetParent(env, false);
            keyLight = keyGo.AddComponent<Light>();
            keyLight.type = LightType.Directional;
            keyLight.color = C(255, 226, 186);
            keyLight.intensity = 1.38f;
            keyLight.shadows = LightShadows.None;
            keyGo.transform.rotation = Quaternion.Euler(50f, -22f, 0f);

            fillLight = MakePointLight("FillNearCamera", env, new Vector3(0.4f, 4.4f, -4.6f), C(178, 202, 208), 1.0f, 18f);
            MakePointLight("StackGlow", env, new Vector3(-2.25f, 1.10f, -0.55f), C(255, 202, 132), 0.38f, 4.4f);

            // opening (wide) lighting: soft key + warm rims behind the columns; gameplay is brighter
            introKeyLight = MakePointLight("IntroKey", env, new Vector3(0f, 3.4f, -2.4f), C(255, 208, 150), 0f, 10.0f);
            introRimLights[0] = MakePointLight("IntroRimLeft", env, new Vector3(-2.2f, 3.1f, 2.6f), C(255, 174, 92), 0f, 6.0f);
            introRimLights[1] = MakePointLight("IntroRimRight", env, new Vector3(2.2f, 3.1f, 2.6f), C(255, 174, 92), 0f, 6.0f);

            // ---------------- materials
            Material mFloor = NewMat(C(22, 32, 36), 0.05f, 0.30f, Color.black, 0f);
            Material mWall = NewMat(C(16, 32, 36), 0.05f, 0.18f, Color.black, 0f);
            Material mDais = NewMat(C(23, 37, 40), 0.10f, 0.34f, Color.black, 0f);
            Material mRunner = NewMat(C(58, 27, 27), 0.02f, 0.14f, Color.black, 0f);
            Material mGold = NewMat(C(188, 148, 82), 0.45f, 0.58f, C(90, 62, 24), 0.18f);
            Material mGoldBright = NewMat(C(222, 180, 104), 0.42f, 0.62f, C(100, 72, 28), 0.25f);
            Material mBronze = NewMat(C(104, 78, 44), 0.42f, 0.46f, C(58, 38, 14), 0.14f);
            Material mColumn = NewMat(C(46, 28, 26), 0.12f, 0.38f, Color.black, 0f);
            Material mGateOuter = NewMat(C(112, 86, 48), 0.40f, 0.46f, Color.black, 0f);
            gateMat = NewMat(C(20, 39, 39), 0.10f, 0.38f, GateDimEmission, 1f);
            Material mOrb = NewMat(C(255, 210, 140), 0.05f, 0.4f, orbEmission, 1.5f);
            orbMat = mOrb;
            Material mLantern = NewMat(C(255, 190, 120), 0.05f, 0.4f, C(255, 176, 92), 1.5f);

            // ---------------- great hall shell (wide establishing view needs real depth)
            Prim(PrimitiveType.Cube, "Floor", env, new Vector3(0f, -0.05f, -1.2f), new Vector3(18f, 0.1f, 15.6f), mFloor);
            Prim(PrimitiveType.Cube, "BackWall", env, new Vector3(0f, 3.3f, 4.44f), new Vector3(18f, 6.8f, 0.2f), mWall);
            Prim(PrimitiveType.Cube, "Runner", env, new Vector3(0f, 0.006f, -0.9f), new Vector3(2.6f, 0.012f, 9.6f), mRunner);
            Prim(PrimitiveType.Cube, "BackWallTrim", env, new Vector3(0f, 0.28f, 4.32f), new Vector3(17.4f, 0.06f, 0.03f), mGold, null, false);
            Prim(PrimitiveType.Cube, "BackWallTrimHigh", env, new Vector3(0f, 5.95f, 4.32f), new Vector3(17.4f, 0.05f, 0.03f), mGold, null, false);

            // circular stage under the three ring-bearing columns
            Prim(PrimitiveType.Cylinder, "StageEdge", env, new Vector3(0f, 0.045f, 1.12f), new Vector3(7.4f, 0.035f, 7.4f), mGold);
            Prim(PrimitiveType.Cylinder, "StageTop", env, new Vector3(0f, 0.082f, 1.12f), new Vector3(7.0f, 0.018f, 7.0f), mDais);

            // colonnade + hanging lanterns (environment framing only, far outside the puzzle)
            float[] colX = { -4.70f, 4.70f };
            float[] colZ = { -0.30f, 2.90f };
            for (int xi = 0; xi < colX.Length; xi++)
            {
                for (int zi = 0; zi < colZ.Length; zi++)
                {
                    float x = colX[xi], z = colZ[zi];
                    Prim(PrimitiveType.Cylinder, "Column", env, new Vector3(x, 3.1f, z), new Vector3(0.42f, 3.1f, 0.42f), mColumn);
                    Prim(PrimitiveType.Cylinder, "ColumnBase", env, new Vector3(x, 0.14f, z), new Vector3(0.74f, 0.14f, 0.74f), mGold);
                    Prim(PrimitiveType.Cylinder, "ColumnCap", env, new Vector3(x, 6.2f, z), new Vector3(0.74f, 0.12f, 0.74f), mGold);
                    Prim(PrimitiveType.Cylinder, "ColumnBand", env, new Vector3(x, 1.10f, z), new Vector3(0.48f, 0.05f, 0.48f), mGold);
                    Prim(PrimitiveType.Cylinder, "ColumnBandHigh", env, new Vector3(x, 5.70f, z), new Vector3(0.48f, 0.05f, 0.48f), mGold);
                }
            }
            for (int xi = 0; xi < 2; xi++)
            {
                float lx = colX[xi] * 0.84f;
                Prim(PrimitiveType.Sphere, "Lantern", env, new Vector3(lx, 4.15f, 1.05f), new Vector3(0.32f, 0.40f, 0.32f), mLantern);
                MakePointLight("LanternLight", env, new Vector3(lx, 4.10f, 1.05f), C(255, 176, 96), 0.85f, 9.0f);
            }

            // ---------------- 岁门 + seal backing disc (the seal itself is built by BuildSeal)
            Prim(PrimitiveType.Cylinder, "GateOuter", env, new Vector3(0f, 3.72f, 4.30f), new Vector3(2.36f, 0.045f, 2.36f), mGateOuter, new Vector3(90f, 0f, 0f));
            Prim(PrimitiveType.Cylinder, "GateInner", env, new Vector3(0f, 3.72f, 4.19f), new Vector3(1.90f, 0.014f, 1.90f), gateMat, new Vector3(90f, 0f, 0f));
            gateLight = MakePointLight("GateLight", env, new Vector3(0f, 3.65f, 3.45f), C(255, 188, 104), 0.50f, 11.0f);
            gateLabel = null;

            // ---------------- three bust-topped columns (these ARE the Hanoi pegs; rings sleeve onto them)
            Color[] pillarColors = { C(172, 96, 68), C(226, 202, 146), C(112, 154, 135) };
            Material[] pillarMats = new Material[3];
            string[] bustModels = { "Busts/HorseBust", "Busts/RamBust", "Busts/HorseBust" };
            string[] bustTextures = { "Busts/HorseBust", "Busts/RamBust", "Busts/HorseBust" };
            Color[] bustTints = { C(255, 222, 200), C(246, 234, 212), C(210, 238, 228) };
            for (int i = 0; i < 3; i++)
            {
                float x = PegX[i];
                float z = PegZ + PegZOff[i];
                pillarMats[i] = NewMat(pillarColors[i], 0.34f, 0.58f, C(70, 46, 20), 0.16f);
                bool usedBust = BuildBustColumn(i, puzzle, bustModels[i], bustTextures[i], bustTints[i], mGoldBright, mBronze);
                if (!usedBust)
                {
                    // fallback stele so the game still runs without the imported bust meshes
                    Prim(PrimitiveType.Cylinder, "SteleBase_" + i, puzzle, new Vector3(x, StageTop + 0.10f, z), new Vector3(1.0f, 0.10f, 1.0f), mBronze);
                    Prim(PrimitiveType.Cylinder, "SteleShaft_" + i, puzzle, new Vector3(x, (ColumnBaseTop + ColumnShaftTop) * 0.5f, z), new Vector3(0.52f, (ColumnShaftTop - ColumnBaseTop) * 0.5f, 0.52f), pillarMats[i]);
                    Prim(PrimitiveType.Cylinder, "SteleCapital_" + i, puzzle, new Vector3(x, ColumnShaftTop + 0.11f, z), new Vector3(0.64f, 0.11f, 0.86f), mGoldBright);
                    Prim(PrimitiveType.Sphere, "SteleCrest_" + i, puzzle, new Vector3(x, ColumnAbacusTop + 0.42f, z), new Vector3(0.5f, 0.84f, 0.5f), pillarMats[i]);
                }
            }

            // ---------------- hollow toothed rings (build all 7; difficulty hides the extras)
            Material mRingAccent = NewMat(C(46, 30, 13), 0.38f, 0.48f, C(26, 16, 5), 1f);
            // Monotonic light-to-dark tint by ring size: makes the size order readable at a glance
            // even when rings are stacked together.
            Color[] gearColors = { Color.black, C(246, 224, 168), C(230, 196, 126), C(214, 170, 100), C(198, 145, 78), C(182, 122, 62), C(164, 100, 52), C(146, 82, 44) };
            for (int d = 1; d <= HanoiRules.MaxDisks; d++)
            {
                diskMats[d] = NewMat(gearColors[d], 0.34f, 0.50f, baseDiskEmission, 1f);
                GameObject go = CreateRingDisk(d, diskMats[d], mRingAccent, puzzle);
                diskTf[d] = go.transform;
                diskColliders[d] = go.GetComponent<Collider>();
            }

            // ---------------- spirit orb above the gate + light
            GameObject orbGo = Prim(PrimitiveType.Sphere, "SpiritOrb", fx, new Vector3(0f, 5.22f, 3.86f), new Vector3(0.28f, 0.28f, 0.28f), mOrb);
            orbTf = orbGo.transform;
            orbBasePos = orbTf.position;
            orbLight = MakePointLight("SpiritOrbLight", fx, new Vector3(0f, 5.18f, 3.7f), C(255, 198, 120), 1.2f, 6.0f);

            // ---------------- landing halo for the held ring + seal on the gate
            ghostMat = NewTransparent(transparentMaterial, C(140, 235, 176, 0.70f));
            GameObject ghostGo = new GameObject("GhostLandingRing");
            ghostGo.transform.SetParent(fx, false);
            ghostGo.AddComponent<MeshFilter>().sharedMesh = ProceduralMeshes.CreateFlatRing(0.84f, 1.0f, 56);
            MeshRenderer gmr = ghostGo.AddComponent<MeshRenderer>();
            gmr.sharedMaterial = ghostMat;
            gmr.shadowCastingMode = ShadowCastingMode.Off;
            gmr.receiveShadows = false;
            ghost = ghostGo;
            ghost.SetActive(false);

            // ---------------- keyboard column cursors (base ring + full-height glow column, shown on the selected column)
            for (int p = 0; p < 3; p++)
            {
                // base halo on the floor under the column
                kbCursorMats[p] = NewTransparent(transparentMaterial, C(255, 196, 82, 0.85f));
                GameObject kGo = new GameObject("KeyboardCursor_" + p);
                kGo.transform.SetParent(fx, false);
                kGo.AddComponent<MeshFilter>().sharedMesh = ProceduralMeshes.CreateFlatRing(1.20f, 1.62f, 56);
                MeshRenderer kmr = kGo.AddComponent<MeshRenderer>();
                kmr.sharedMaterial = kbCursorMats[p];
                kmr.shadowCastingMode = ShadowCastingMode.Off;
                kmr.receiveShadows = false;
                kGo.transform.position = new Vector3(PegX[p], 0.02f, PegWorldZ(p));
                kGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                kbCursor[p] = kGo;
                kGo.SetActive(false);

                // full-height glow column wrapping the whole selected column (base + shaft + capital + bust)
                kbCursorBeamMats[p] = NewTransparent(transparentMaterial, C(255, 206, 96, 0.30f));
                GameObject bGo = new GameObject("KeyboardCursorBeam_" + p);
                bGo.transform.SetParent(fx, false);
                bGo.AddComponent<MeshFilter>().sharedMesh = ProceduralMeshes.CreateColumnShell(0.52f, 0.70f, 3.35f, 24);
                MeshRenderer bmr = bGo.AddComponent<MeshRenderer>();
                bmr.sharedMaterial = kbCursorBeamMats[p];
                bmr.shadowCastingMode = ShadowCastingMode.Off;
                bmr.receiveShadows = false;
                bGo.transform.position = new Vector3(PegX[p], 0.10f + 1.675f, PegWorldZ(p));
                kbCursorBeam[p] = bGo;
                bGo.SetActive(false);
            }

            BuildRamBinding(fx);
            BuildSeal(fx);
        }

        // ================================================================== OPENING CINEMATIC
        // A minimal cosmic sequence: a UFO flies toward a blue planet, a ram head bursts out as if fleeing,
        // several chains surge after it and lock it down and drag it back; a second UFO dives in to rescue;
        // then a blackout and a slow "eye-opening" reveal to a floating parchment that recounts the temporal
        // catastrophe and the Hanoi rules, with a single 破 (traditional) button to start.

        private void BuildIntroCinematic()
        {
            introRoot = new GameObject("IntroCinematic").transform;
            introRoot.SetParent(transform, false);

            // deep-space is provided by the intro camera's solid background colour; scattered stars + planet + UFOs
            Material mStar = NewMat(C(220, 232, 244), 0f, 0.2f, C(200, 220, 255), 2.0f);
            var starRng = new System.Random(20261224);
            for (int i = 0; i < 90; i++)
            {
                float a = (float)(starRng.NextDouble() * Mathf.PI * 2.0);
                float e = (float)(starRng.NextDouble() * Mathf.PI - Mathf.PI * 0.5);
                float r = 22f + (float)starRng.NextDouble() * 14f;
                float x = Mathf.Cos(e) * Mathf.Cos(a) * r;
                float y = Mathf.Sin(e) * r * 0.6f + 3f;
                float z = 6f + Mathf.Sin(a) * Mathf.Cos(e) * r;
                float s = 0.03f + (float)starRng.NextDouble() * 0.08f;
                Prim(PrimitiveType.Sphere, "Star_" + i, introRoot, new Vector3(x, y, z), new Vector3(s, s, s), mStar);
            }

            // blue planet (the "蓝星"): large sphere with soft emission, off to the upper-right of the flight path
            Material mPlanet = NewMat(C(52, 132, 196), 0.05f, 0.55f, C(36, 110, 200), 0.9f);
            GameObject planetGo = Prim(PrimitiveType.Sphere, "BluePlanet", introRoot, new Vector3(7f, 3.4f, 3f), new Vector3(4.6f, 4.6f, 4.6f), mPlanet);
            planetTf = planetGo.transform;
            // faint atmosphere rim
            Material mAtmo = NewTransparent(transparentMaterial, C(120, 200, 255, 0.16f));
            Prim(PrimitiveType.Sphere, "PlanetAtmo", introRoot, new Vector3(7f, 3.4f, 3f), new Vector3(5.0f, 5.0f, 5.0f), mAtmo);

            // UFO #1 (the protagonist ship) — a flying saucer: dome + disc + under-glow ring + pulsing lights
            ufoTf = BuildUfo(introRoot, "UFO_Chaser", new Vector3(-9f, 0.6f, -2f), C(150, 172, 196), C(96, 220, 255));
            ufoHome = ufoTf.position;

            // the fleeing ram head (reuses RamBust): instantiate the bust prefab at a small scale
            introRamWrap = new GameObject("FleeingRam").transform;
            introRamWrap.SetParent(introRoot, false);
            GameObject ramPrefab = Resources.Load<GameObject>("Busts/RamBust");
            Material ramIntroMat = NewBustMaterial("Busts/RamBust", C(246, 234, 212));
            if (ramPrefab != null)
            {
                GameObject ramGo = Instantiate(ramPrefab);
                ramGo.transform.SetParent(introRamWrap, false);
                ramGo.transform.localPosition = Vector3.zero;
                ramGo.transform.localRotation = Quaternion.identity;
                ramGo.transform.localScale = Vector3.one * 1.6f;
                foreach (Renderer r in ramGo.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = ramIntroMat;
                introRamTf = ramGo.transform;
            }
            else
            {
                // fallback: a simple horned head built from primitives
                GameObject fb = new GameObject("RamFallback");
                fb.transform.SetParent(introRamWrap, false);
                Prim(PrimitiveType.Sphere, "Head", fb.transform, Vector3.zero, new Vector3(0.5f, 0.42f, 0.5f), ramIntroMat);
                Prim(PrimitiveType.Cylinder, "HornL", fb.transform, new Vector3(-0.28f, 0.32f, 0f), new Vector3(0.09f, 0.34f, 0.09f), ramIntroMat, new Vector3(0f, 0f, -28f));
                Prim(PrimitiveType.Cylinder, "HornR", fb.transform, new Vector3(0.28f, 0.32f, 0f), new Vector3(0.09f, 0.34f, 0.09f), ramIntroMat, new Vector3(0f, 0f, 28f));
                introRamTf = fb.transform;
            }
            // the ram flees toward the viewer: the RamBust model already faces -Z (toward the camera).
            // It starts as a tiny speck on the planet's surface and grows into its fleeing position during FlyIn.
            introRamFleePos = new Vector3(4.2f, 1.6f, 1.4f);
            introRamWrap.localRotation = Quaternion.identity;
            introRamWrap.localPosition = introRamFleePos;
            introRamWrap.localScale = Vector3.one * 0.01f;

            // seizing chains: 5 chains, each a line of interlocking torus links that surge toward the ram
            introChains = new Transform[5][];
            introChainMesh = ProceduralMeshes.CreateChainLink(0.30f, 0.18f, 0.030f);
            Material mChain = NewMat(C(150, 158, 180), 0.75f, 0.55f, C(90, 120, 200), 2.2f);
            for (int i = 0; i < introChains.Length; i++)
            {
                introChains[i] = new Transform[IntroChainLinks];
                for (int k = 0; k < IntroChainLinks; k++)
                {
                    GameObject cg = new GameObject("SeizeLink_" + i + "_" + k);
                    cg.transform.SetParent(introRoot, false);
                    cg.AddComponent<MeshFilter>().sharedMesh = introChainMesh;
                    MeshRenderer mr = cg.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = mChain;
                    mr.shadowCastingMode = ShadowCastingMode.On;
                    mr.receiveShadows = false;
                    cg.SetActive(false);
                    introChains[i][k] = cg.transform;
                }
            }

            // rescue UFO (a second saucer that dives in behind the ram)
            rescueUfoTf = BuildUfo(introRoot, "UFO_Rescue", new Vector3(9f, 1.2f, 1.5f), C(190, 150, 120), C(255, 170, 90));
            rescueUfoTf.gameObject.SetActive(false);

            // the parchment is drawn as an IMGUI panel in DrawIntro (no 3D object needed)

            // intro camera: independent, looks down the -Z flight corridor
            GameObject icamGo = new GameObject("Intro Camera");
            icamGo.transform.SetParent(introRoot, false);
            Camera icam = icamGo.AddComponent<Camera>();
            icam.clearFlags = CameraClearFlags.SolidColor;
            icam.backgroundColor = C(4, 8, 14);
            icam.fieldOfView = 46f;
            icam.nearClipPlane = 0.05f;
            icam.farClipPlane = 80f;
            icamGo.transform.position = new Vector3(0f, 0.6f, -8f);
            icamGo.transform.LookAt(new Vector3(0f, 0.4f, 0f));
            introCam = icamGo.transform;

            // a soft key light for the cosmic scene
            MakePointLight("IntroCosmicKey", introRoot, new Vector3(0f, 2.5f, -4f), C(190, 220, 255), 1.2f, 20f);
            MakePointLight("IntroRamRim", introRoot, new Vector3(3f, 1.5f, 1f), C(255, 214, 150), 1.4f, 8f);

            // start in the cinematic state: hide the hall, show only the cosmic scene
            introRoot.gameObject.SetActive(true);
            if (mainSceneRoot != null) mainSceneRoot.gameObject.SetActive(false);
            cam.enabled = false;
            introCam.GetComponent<Camera>().enabled = true;
            SetIntroStage(IntroStage.FlyIn);
        }

        private Transform BuildUfo(Transform parent, string name, Vector3 pos, Color bodyTint, Color lightTint)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = pos;

            Material mBody = NewMat(bodyTint, 0.65f, 0.6f, Color.black, 0f);
            Material mGlass = NewMat(lightTint, 0.1f, 0.7f, lightTint, 1.6f);
            Material mRing = NewMat(lightTint, 0.1f, 0.6f, lightTint, 2.2f);

            // saucer disc (flattened sphere)
            Prim(PrimitiveType.Sphere, "Disc", root.transform, Vector3.zero, new Vector3(1.5f, 0.42f, 1.5f), mBody);
            // glass dome on top
            Prim(PrimitiveType.Sphere, "Dome", root.transform, new Vector3(0f, 0.34f, 0f), new Vector3(0.7f, 0.5f, 0.7f), mGlass);
            // under-glow ring
            Prim(PrimitiveType.Cylinder, "GlowRing", root.transform, new Vector3(0f, -0.18f, 0f), new Vector3(0.8f, 0.04f, 0.8f), mRing);
            // a few pulsing side lights
            Material mLight = NewMat(lightTint, 0f, 0.5f, lightTint, 3.0f);
            Prim(PrimitiveType.Sphere, "NavL", root.transform, new Vector3(-1.25f, -0.05f, 0f), new Vector3(0.12f, 0.12f, 0.12f), mLight);
            Prim(PrimitiveType.Sphere, "NavR", root.transform, new Vector3(1.25f, -0.05f, 0f), new Vector3(0.12f, 0.12f, 0.12f), mLight);
            return root.transform;
        }

        private void SetIntroStage(IntroStage s)
        {
            introStage = s;
            introStageT = 0f;
            introStageEnter = Time.unscaledTime;
        }

        private void UpdateIntroCinematic(float dt)
        {
            if (phase != Phase.Intro) return;
            if (introRoot == null) return;

            introStageT += dt;

            switch (introStage)
            {
                case IntroStage.FlyIn:
                    UpdateIntroFlyIn(dt);
                    break;
                case IntroStage.Flee:
                    UpdateIntroFlee(dt);
                    break;
                case IntroStage.Seize:
                    UpdateIntroSeize(dt);
                    break;
                case IntroStage.Rescue:
                    UpdateIntroRescue(dt);
                    break;
                case IntroStage.Blackout:
                    UpdateIntroBlackout(dt);
                    break;
                case IntroStage.BlinkIn:
                    UpdateIntroBlinkIn(dt);
                    break;
                case IntroStage.Parchment:
                    UpdateIntroParchment(dt);
                    break;
            }
        }

        private void UpdateIntroFlyIn(float dt)
        {
            // UFO cruises from the far left toward the upper-right, approaching the planet
            Vector3 target = new Vector3(0f, 0.7f, -1.6f);
            ufoTf.position = Vector3.Lerp(ufoHome, target, Mathf.SmoothStep(0f, 1f, introStageT / 2.6f));
            ufoTf.rotation = Quaternion.Slerp(ufoTf.rotation, Quaternion.LookRotation(target - ufoTf.position), dt * 2f);
            // gentle hover wobble
            ufoTf.position += Vector3.up * Mathf.Sin(Time.time * 6f) * 0.05f;

            // the ram emerges from the blue planet as a tiny speck, slowly swelling into its fleeing position.
            // A strong ease-in keeps it nearly invisible early, then it grows quickly toward the camera.
            Vector3 planetPos = planetTf != null ? planetTf.position : new Vector3(7f, 3.4f, 3f);
            Vector3 spawn = planetPos + (introRamFleePos - planetPos).normalized * 2.4f; // a point on the planet's near surface
            float u = Mathf.Clamp01(introStageT / 2.8f);
            float grow = u * u * u * u; // quartic ease-in: lingers as a dot, then swells
            introRamWrap.localScale = Vector3.one * Mathf.Lerp(0.004f, 1.6f, grow);
            introRamWrap.localPosition = Vector3.Lerp(spawn, introRamFleePos, grow);

            if (introStageT >= 2.8f) SetIntroStage(IntroStage.Flee);
        }

        private void UpdateIntroFlee(float dt)
        {
            // the ram head bursts out of the planet and flees down-left toward the camera
            if (introStageT == 0f) introRamVel = new Vector3(-1.6f, -0.1f, -4.5f);
            Vector3 p = introRamWrap.localPosition + introRamVel * dt;
            introRamWrap.localPosition = p;
            // slight panic tumble (keeps roughly facing the camera)
            introRamWrap.localRotation = Quaternion.Euler(Mathf.Sin(introStageT * 6f) * 14f, Mathf.Sin(introStageT * 8f) * 22f, 0f);
            // the chaser UFO follows behind the ram
            Vector3 chase = p + new Vector3(0.3f, 0.7f, 2.4f);
            ufoTf.position = Vector3.Lerp(ufoTf.position, chase, dt * 5f);
            ufoTf.rotation = Quaternion.LookRotation(p - ufoTf.position);
            if (introStageT >= 1.9f) SetIntroStage(IntroStage.Seize);
        }

        private void UpdateIntroSeize(float dt)
        {
            // chains burst out of the blue planet, seize the ram and drag it back toward the planet
            Vector3 ramPos = introRamWrap.localPosition;
            Vector3 planetPos = planetTf != null ? planetTf.position : new Vector3(7f, 3.4f, 3f);
            float t = introStageT / 1.4f;
            for (int i = 0; i < introChains.Length; i++)
            {
                // each chain surges in as a line of links, one after another
                if (t < i * 0.12f)
                {
                    for (int k = 0; k < IntroChainLinks; k++) introChains[i][k].gameObject.SetActive(false);
                    continue;
                }
                float a = -45f + i * 22.5f; // fan of angles around the planet-ram axis
                // origin sits on the planet's near surface, fanned around the direction toward the ram
                Vector3 towardRam = (ramPos - planetPos).normalized;
                Vector3 basis = Vector3.Cross(towardRam, Vector3.up).normalized;
                if (basis.sqrMagnitude < 0.01f) basis = Vector3.right;
                Vector3 fanDir = (towardRam + basis * Mathf.Sin(a * Mathf.Deg2Rad) * 0.5f + Vector3.up * Mathf.Cos(a * Mathf.Deg2Rad) * 0.3f).normalized;
                Vector3 origin = planetPos + fanDir * 2.35f; // planet radius (slightly proud of the surface)
                Vector3 dir = (ramPos - origin).normalized;
                float total = Vector3.Distance(origin, ramPos);
                float linkLen = total / IntroChainLinks;
                for (int k = 0; k < IntroChainLinks; k++)
                {
                    // links burst out from the planet surface toward the ram almost instantly (a sharp lunge)
                    float reach = Mathf.Clamp01(t * 2.4f - i * 0.12f);
                    Vector3 center = origin + dir * (linkLen * (k + 0.5f));
                    introChains[i][k].position = center;
                    // link plane normal faces along the chain direction; alternate links twist 90° to interlock
                    Quaternion face = Quaternion.FromToRotation(Vector3.forward, dir);
                    Quaternion twist = Quaternion.AngleAxis((k % 2 == 0 ? 0f : 90f), dir);
                    introChains[i][k].rotation = twist * face;
                    introChains[i][k].localScale = Vector3.one * 1.35f;
                    introChains[i][k].gameObject.SetActive(k < IntroChainLinks * reach);
                }
            }
            // the ram is dragged back toward the planet
            introRamWrap.localPosition = Vector3.Lerp(introRamWrap.localPosition, planetPos + (introRamWrap.localPosition - planetPos).normalized * 4.6f, dt * 1.2f);
            introRamWrap.localRotation = Quaternion.Slerp(introRamWrap.localRotation, Quaternion.Euler(0f, 0f, 20f), dt * 3f);
            if (introStageT >= 1.4f) SetIntroStage(IntroStage.Rescue);
        }

        private void UpdateIntroRescue(float dt)
        {
            // the rescue UFO dives in from the right, then the screen cuts to black
            rescueUfoTf.gameObject.SetActive(true);
            Vector3 ramPos = introRamWrap.localPosition;
            rescueUfoTf.position = Vector3.Lerp(new Vector3(9f, 1.2f, 1.5f), ramPos + new Vector3(1.1f, 0.3f, 0.5f), Mathf.SmoothStep(0f, 1f, introStageT / 1.1f));
            rescueUfoTf.rotation = Quaternion.LookRotation(ramPos - rescueUfoTf.position);
            if (introStageT >= 1.1f) SetIntroStage(IntroStage.Blackout);
        }

        private void UpdateIntroBlackout(float dt)
        {
            // hold black for a beat, then blink in
            if (introStageT >= 1.0f) SetIntroStage(IntroStage.BlinkIn);
        }

        private void UpdateIntroBlinkIn(float dt)
        {
            eyeBlink = Mathf.SmoothStep(0f, 1f, introStageT / 1.6f);
            if (introStageT >= 1.6f) SetIntroStage(IntroStage.Parchment);
        }

        private void UpdateIntroParchment(float dt)
        {
            // parchment is drawn as IMGUI in DrawIntro; nothing to animate here
        }

        private void SkipIntroToGameplay()
        {
            introRoot.gameObject.SetActive(false);
            if (mainSceneRoot != null) mainSceneRoot.gameObject.SetActive(true);
            cam.enabled = true;
            if (introCam != null) introCam.GetComponent<Camera>().enabled = false;
            BeginFromIntro();
        }

        private void StartFromParchment()
        {
            if (phase != Phase.Intro) return;
            if (introStage != IntroStage.Parchment) SetIntroStage(IntroStage.Parchment);
            ApplyDifficulty(numDisks);
            introRoot.gameObject.SetActive(false);
            if (mainSceneRoot != null) mainSceneRoot.gameObject.SetActive(true);
            cam.enabled = true;
            if (introCam != null) introCam.GetComponent<Camera>().enabled = false;
            BeginFromIntro();
        }

        private void ApplyDifficulty(int disks)
        {
            numDisks = Mathf.Clamp(disks, HanoiRules.MinDisks, HanoiRules.MaxDisks);
            HanoiRules.SetDifficulty(numDisks);
            remaining = HanoiRules.TimeLimitSeconds;
            // re-layout so only the active rings are shown and stacked on the start column
            ResetBoardCore();
            LayoutDisks();
        }

        private GameObject CreateRingDisk(int d, Material mainMat, Material accentMat, Transform parent)
        {
            Mesh mesh = ProceduralMeshes.CreateToothedRing(RingBodyR[d], RingTipR[d], RingBoreR[d], RingHeight[d], RingTeeth[d], d * 17 + 3);
            GameObject go = new GameObject("ToothedRing_" + d);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { mainMat, accentMat };
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
            // lightweight picking proxy: a box around the whole annular ring
            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.size = new Vector3(RingTipR[d] * 2f, RingHeight[d], RingTipR[d] * 2f);
            return go;
        }

        // ================================================================== UI SETUP
        private void InitUi()
        {
            whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            whiteTex.SetPixel(0, 0, Color.white);
            whiteTex.Apply();
            whiteTex.hideFlags = HideFlags.HideAndDontSave;

            parchmentTexture = Resources.Load<Texture2D>("Textures/Parchment");
            if (parchmentTexture != null) parchmentTexture.hideFlags = HideFlags.DontSave;

            string[] names = { "Microsoft YaHei", "SimHei", "PingFang SC", "Noto Sans CJK SC", "WenQuanYi Micro Hei", "Arial" };
            uiFont = Font.CreateDynamicFontFromOSFont(names, 28);
            if (uiFont == null) uiFont = Font.CreateDynamicFontFromOSFont("Arial", 28);

            workLabel = new GUIStyle();
            workLabel.richText = true;
            workLabel.wordWrap = true;
            workLabel.clipping = TextClipping.Clip;
            workLabel.padding = new RectOffset(0, 0, 0, 0);
            workLabel.normal.textColor = Ivory;
            workLabel.alignment = TextAnchor.MiddleLeft;
        }

        private void Fill(Rect r, Color c)
        {
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, whiteTex, ScaleMode.StretchToFill, false);
            GUI.color = old;
        }

        private void DrawPanel(Rect r, Color fill, Color border, float bw = 2f)
        {
            Fill(r, border);
            Fill(new Rect(r.x + bw, r.y + bw, r.width - 2f * bw, r.height - 2f * bw), fill);
        }

        private void Label(float x, float y, float w, float h, string text, int size, Color color, TextAnchor anchor = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal, bool wrap = true)
        {
            workLabel.font = uiFont;
            workLabel.fontSize = size;
            workLabel.fontStyle = style;
            workLabel.alignment = anchor;
            workLabel.wordWrap = wrap;
            workLabel.normal.textColor = color;
            GUI.Label(new Rect(x, y, w, h), text, workLabel);
        }

        private void RegisterBlock(Rect r)
        {
            blockRects.Add(r);
        }

        private bool Button(Rect r, string text, ButtonKind kind, bool enabled = true, int fontSize = 26)
        {
            RegisterBlock(r);
            // keyboard navigation: register this button as a focusable menu item (index = its position)
            if (enabled) focusButtons.Add(r);
            int focusId = enabled ? focusButtons.Count - 1 : -1;
            bool hover = enabled && r.Contains(guiMouse);
            bool keyboardHover = enabled && focusId == focusIndex;
            bool clicked = enabled && GUI.Button(r, GUIContent.none, GUIStyle.none);

            Color bg, border, fg;
            if (!enabled)
            {
                bg = C(27, 40, 43); border = C(48, 66, 68); fg = C(112, 128, 128);
            }
            else if (kind == ButtonKind.Primary)
            {
                bg = (hover || keyboardHover) ? C(66, 108, 86) : C(43, 77, 61);
                border = (hover || keyboardHover) ? C(236, 201, 126) : C(128, 158, 130);
                fg = C(247, 242, 230);
            }
            else if (kind == ButtonKind.Secondary)
            {
                bg = (hover || keyboardHover) ? C(38, 61, 64) : C(25, 43, 46);
                border = (hover || keyboardHover) ? Gold : C(68, 96, 97);
                fg = (hover || keyboardHover) ? Gold : Ivory;
            }
            else
            {
                bg = (hover || keyboardHover) ? C(88, 47, 43) : C(47, 34, 33);
                border = (hover || keyboardHover) ? C(232, 128, 112) : C(98, 67, 63);
                fg = (hover || keyboardHover) ? C(250, 208, 200) : C(208, 170, 164);
            }

            DrawPanel(r, bg, border, 2f);
            Label(r.x + 8f, r.y, r.width - 16f, r.height, text, fontSize, fg, TextAnchor.MiddleCenter, FontStyle.Normal, false);
            return clicked;
        }

        /// <summary>Four difficulty tiers (4..7 rings). Sets chosenDisks when a tier is clicked, otherwise 0.</summary>
        private void DrawDifficultyPicker(float x, float y, float dw, float gap, out int chosenDisks)
        {
            chosenDisks = 0;
            string[] diffNames = { "简单 · 4 环", "困难 · 5 环", "挑战 · 6 环", "极限 · 7 环" };
            for (int i = 0; i < 4; i++)
            {
                int disks = HanoiRules.MinDisks + i;
                bool selected = numDisks == disks;
                Rect br = new Rect(x + i * (dw + gap), y, dw, 54f);
                if (Button(br, diffNames[i], selected ? ButtonKind.Primary : ButtonKind.Secondary, true, 21))
                    chosenDisks = disks;
            }
        }

        private string DifficultySummary(string highlightHex)
        {
            return "当前：<color=" + highlightHex + ">" + HanoiRules.DifficultyName(numDisks) + "</color>"
                + " · 共 " + numDisks + " 环 · 最少 " + HanoiRules.MinMoves + " 步 · 时限 " + FormatTime(HanoiRules.TimeLimitSeconds);
        }

        // ================================================================== ON GUI
        private void OnGUI()
        {
            blockRects.Clear();
            focusButtons.Clear();
            float sx = Mathf.Max(0.01f, Screen.width / RefW);
            float sy = Mathf.Max(0.01f, Screen.height / RefH);
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(sx, sy, 1f));
            guiMouse = new Vector2(Input.mousePosition.x / sx, (Screen.height - Input.mousePosition.y) / sy);

            int menuId = 0;
            if (phase == Phase.Intro)
            {
                DrawIntro();
                if (introStage == IntroStage.Parchment) menuId = 1;
            }
            else if (paused)
            {
                DrawPause();
                menuId = 2;
            }
            else
            {
                DrawHud();
                DrawToast();
                if (phase == Phase.Won && resultPanelVisible) { DrawWon(); menuId = 3; }
                else if (phase == Phase.Lost && resultPanelVisible) { DrawLost(); menuId = 4; }
            }
            DrawSealOverlay();

            // reset focus when the visible menu changes (keyboard nav runs in Update via HandleMenuNavigation)
            if (menuId != menuContextId) { menuContextId = menuId; focusIndex = 0; }

            GUI.matrix = old;
        }

        /// <summary>
        /// Keyboard navigation over the currently shown menu buttons (runs in Update, once per frame).
        /// Up/Down (or W/S) move the focus, Enter / Space confirms. Focus order = button draw order.
        /// </summary>
        private void HandleMenuNavigation()
        {
            if (focusButtons.Count == 0) return;

            // only act when a menu is actually visible
            bool menuUp = paused
                       || (phase == Phase.Won && resultPanelVisible)
                       || (phase == Phase.Lost && resultPanelVisible)
                       || (phase == Phase.Intro && introStage == IntroStage.Parchment);
            if (!menuUp) return;

            if (focusIndex < 0 || focusIndex >= focusButtons.Count) focusIndex = 0;

            if (UpKeyDown() || LeftKeyDown()) focusIndex = (focusIndex - 1 + focusButtons.Count) % focusButtons.Count;
            if (DownKeyDown() || RightKeyDown()) focusIndex = (focusIndex + 1) % focusButtons.Count;

            if (ConfirmKeyDown()) ConfirmMenuButton(focusIndex);
        }

        /// <summary>Dispatches the action for a focused button, depending on which menu is currently shown.</summary>
        private void ConfirmMenuButton(int index)
        {
            // ---- pause menu: 继续挑战 / 重置星盘 / 退出体验
            if (paused)
            {
                if (index == 0) ResumePause();
                else if (index == 1) ResetFromPause();
                else if (index == 2) QuitGame();
                return;
            }
            // ---- won panel: 4 difficulty tiers / 再玩一次 / 继续观赏 / 退出体验
            if (phase == Phase.Won)
            {
                int tier = HanoiRules.MinDisks + index;
                if (index >= 0 && index < 4) ChangeDifficultyAndRestart(tier);
                else if (index == 4) ReplayAfterWon();
                else if (index == 5) ContinueViewing();
                else if (index == 6) QuitGame();
                return;
            }
            // ---- lost panel: 4 difficulty tiers / 再试一次 / 退出体验
            if (phase == Phase.Lost)
            {
                int tier = HanoiRules.MinDisks + index;
                if (index >= 0 && index < 4) ChangeDifficultyAndRestart(tier);
                else if (index == 4) RetryAfterLost();
                else if (index == 5) QuitGame();
                return;
            }
            // ---- intro parchment: 破
            if (phase == Phase.Intro && introStage == IntroStage.Parchment)
            {
                StartFromParchment();
                return;
            }
        }

        /// <summary>Impact flash + two unlock banners: "枷锁尽碎" when the eye beams tear the chains, "封印破解" when the gate seal shatters.</summary>
        private void DrawSealOverlay()
        {
            if (sealBreakAt < 0f) return;
            float t = Time.unscaledTime - sealBreakAt;
            if (t < 0f) return;
            if (t < 0.34f)
            {
                float a = 0.66f * Mathf.Pow(1f - t / 0.34f, 2.6f);
                Fill(new Rect(0f, 0f, RefW, RefH), new Color(1f, 0.93f, 0.78f, a));
            }
            // phase 1: chains torn by the awakened ram's twin eye beams
            if (t > 0.26f && t < 1.0f)
            {
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.26f, 0.40f, t)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.78f, 1.0f, t)));
                Rect band = new Rect(500f, 700f, 920f, 150f);
                Fill(new Rect(band.x - 60f, band.y + 4f, band.width + 120f, band.height - 8f), C(4, 10, 12, 0.58f * a));
                Fill(new Rect(band.x, band.y + 2f, band.width, 2f), C(236, 196, 112, 0.85f * a));
                Fill(new Rect(band.x, band.y + band.height - 2f, band.width, 2f), C(236, 196, 112, 0.85f * a));
                Label(band.x, band.y + 2f, band.width, 86f, "枷 锁 尽 碎", 78, new Color(1f, 0.86f, 0.52f, a), TextAnchor.MiddleCenter, FontStyle.Bold, false);
                Label(band.x, band.y + 94f, band.width, 36f, "瑞羊觉醒　·　双目神光　·　千年禁锢一朝裂", 28, new Color(1f, 0.94f, 0.82f, a), TextAnchor.MiddleCenter, FontStyle.Normal, false);
            }
            // phase 2: gate seal shatters and the year gate opens
            if (t > 0.95f && t < 3.10f)
            {
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.95f, 1.14f, t)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.68f, 3.10f, t)));
                Rect band = new Rect(500f, 700f, 920f, 150f);
                Fill(new Rect(band.x - 60f, band.y + 4f, band.width + 120f, band.height - 8f), C(4, 10, 12, 0.58f * a));
                Fill(new Rect(band.x, band.y + 2f, band.width, 2f), C(236, 196, 112, 0.85f * a));
                Fill(new Rect(band.x, band.y + band.height - 2f, band.width, 2f), C(236, 196, 112, 0.85f * a));
                Label(band.x, band.y + 2f, band.width, 86f, "封 印 破 解", 78, new Color(1f, 0.84f, 0.48f, a), TextAnchor.MiddleCenter, FontStyle.Bold, false);
                Label(band.x, band.y + 94f, band.width, 36f, "齿轮归羊　·　岁门洞开　·　羊年即启", 28, new Color(1f, 0.94f, 0.82f, a), TextAnchor.MiddleCenter, FontStyle.Normal, false);
            }
        }

        private void DrawIntro()
        {
            RegisterBlock(new Rect(0, 0, RefW, RefH));

            // ---- blackout: full black hold
            if (introStage == IntroStage.Blackout)
            {
                Fill(new Rect(0, 0, RefW, RefH), Color.black);
                return;
            }
            // ---- blink-in: the parchment is already revealed behind the parting "eyelids"
            if (introStage == IntroStage.BlinkIn)
            {
                DrawParchmentContent();
                // eye lids part from the middle, revealing the parchment underneath
                float half = RefH * 0.5f * (1f - eyeBlink);
                Fill(new Rect(0, 0, RefW, half), Color.black);
                Fill(new Rect(0, RefH - half, RefW, half), Color.black);
                return;
            }

            // ---- cinematic stages: keep the frame almost bare
            if (introStage != IntroStage.Parchment)
            {
                return;
            }

            // ---- parchment stage: aged parchment recounting the temporal catastrophe + rules + 破 button
            DrawParchmentContent();
        }

        private void DrawParchmentContent()
        {
            Fill(new Rect(0f, 0f, RefW, RefH), new Color(4, 7, 12, 0.92f));

            // the parchment itself: a real aged-paper texture (CC0, Nia Mi "Old Paper Pack"),
            // stretched over the panel area; its baked vignette provides the aged border.
            Rect parch = new Rect(250f, 60f, 1420f, 960f);
            if (parchmentTexture != null)
            {
                GUI.DrawTexture(parch, parchmentTexture, ScaleMode.StretchToFill, true);
            }
            else
            {
                DrawPanel(parch, C(222, 196, 148), C(150, 112, 56, 0.9f), 3f);
            }
            // subtle inner border to keep the text framed (kept light over the texture)
            DrawPanel(new Rect(parch.x + 16f, parch.y + 16f, parch.width - 32f, parch.height - 32f), new Color(0f, 0f, 0f, 0f), C(120, 82, 40, 0.28f), 1f);

            Label(360f, 96f, 1200f, 54f, "岁 序 金 轮", 48, C(96, 60, 24), TextAnchor.MiddleCenter, FontStyle.Bold, false);
            Label(360f, 152f, 1200f, 26f, "时空事变 · 汉诺塔夺宝", 21, C(128, 90, 42), TextAnchor.MiddleCenter, FontStyle.Normal, false);
            Fill(new Rect(660f, 186f, 600f, 1.5f), C(150, 110, 54, 0.5f));

            // story: concise, cinematic
            Label(320f, 200f, 1280f, 100f,
                "一场时空事变，苍蓝星上岁序错乱——瑞羊被缚，时光停滞不前。\n" +
                "唯有在时砂流尽之前，将齿轮自赤霄尽归瑞羊，才能挣脱枷锁，重启岁序。",
                22, C(72, 48, 20), TextAnchor.UpperLeft);

            // rules (concise)
            Label(320f, 312f, 1280f, 30f, "归 位 之 道", 24, C(138, 92, 38), TextAnchor.MiddleLeft, FontStyle.Bold, false);
            Label(320f, 344f, 1280f, 172f,
                "<color=#5c3c16>·</color> 三柱：左赤霄马柱（起点）　中瑞羊柱（归处）　右青骢马柱（暂存）\n" +
                "<color=#5c3c16>·</color> 齿轮皆始于赤霄马柱，大者在下，小者在上\n" +
                "<color=#5c3c16>·</color> 每次只移一枚，仅可取一柱最上方的齿轮\n" +
                "<color=#5c3c16>·</color> 大齿轮不可压在小齿轮之上\n" +
                "<color=#5c3c16>·</color> 齿轮尽归瑞羊，大下小上，枷锁即碎，时光重启",
                22, C(64, 42, 16), TextAnchor.UpperLeft);

            // ---- difficulty selection (four tiers)
            Label(320f, 540f, 1280f, 30f, "选 择 难 度", 24, C(138, 92, 38), TextAnchor.MiddleLeft, FontStyle.Bold, false);
            int chosenDifficulty;
            DrawDifficultyPicker(320f, 574f, 300f, 18f, out chosenDifficulty);
            if (chosenDifficulty > 0)
            {
                numDisks = chosenDifficulty;
                HanoiRules.SetDifficulty(numDisks);
            }

            Label(320f, 640f, 1280f, 28f, DifficultySummary("#7a4a12"),
                20, C(120, 84, 42), TextAnchor.MiddleLeft, FontStyle.Normal, false);

            // the 破 button (traditional Chinese)
            if (Button(new Rect(760f, 820f, 400f, 112f), "破", ButtonKind.Primary, true, 66))
            {
                StartFromParchment();
                return;
            }
            Label(360f, 960f, 1200f, 24f, "单击「破」开启岁序　·　Enter / 空格 亦可", 16, C(120, 82, 38), TextAnchor.MiddleCenter, FontStyle.Normal, false);
        }

        private void DrawHud()
        {
            // Only the top-center time ("时砂") panel remains; all other HUD boxes are removed.

            // ---- top-center time panel
            Rect timerRect = new Rect(776f, 12f, 368f, 106f);
            RegisterBlock(timerRect);
            Color timerBorder = C(176, 141, 76, 0.60f);
            if (phase == Phase.Playing && remaining <= 30f) timerBorder = C(234, 178, 92, 0.85f);
            if (phase == Phase.Playing && remaining <= 10f) timerBorder = C(241, 132, 116, 0.95f);
            DrawPanel(timerRect, C(9, 24, 26, 0.88f), timerBorder, 2f);
            bool showElapsed = phase == Phase.Unlocking || phase == Phase.Won;
            Label(792f, 17f, 336f, 22f, showElapsed ? "本 局 用 时" : "时　砂", 15, Gold, TextAnchor.MiddleCenter, FontStyle.Bold, false);
            Color timerColor = Ivory;
            if (phase == Phase.Lost) timerColor = Muted;
            else if (showElapsed) timerColor = Gold;
            else if (phase == Phase.Playing && remaining <= 10f) timerColor = Color.Lerp(Danger, Ivory, Mathf.PingPong(Time.unscaledTime * 2.0f, 1f));
            else if (phase == Phase.Playing && remaining <= 30f) timerColor = Amber;
            Label(792f, 34f, 336f, 50f, showElapsed ? FormatTime(finalElapsed) : FormatTime(remaining), 42, timerColor, TextAnchor.MiddleCenter, FontStyle.Bold, false);
            string stateLine;
            if (phase == Phase.AwaitStart) stateLine = "未启 · 拿起柱顶齿环才开始计时";
            else if (phase == Phase.Playing) stateLine = "时砂流逝中";
            else if (phase == Phase.Unlocking) stateLine = "瑞羊觉醒 · 枷锁尽碎 · 岁门洞开…";
            else if (phase == Phase.Won) stateLine = "岁序已归位";
            else stateLine = "时砂已尽";
            Label(792f, 84f, 336f, 22f, stateLine, 15, Muted, TextAnchor.MiddleCenter, FontStyle.Normal, false);

            // ---- keyboard controls hint (bottom bar)
            if (phase == Phase.AwaitStart || phase == Phase.Playing)
            {
                Rect hintRect = new Rect(600f, 1010f, 720f, 40f);
                DrawPanel(hintRect, C(9, 24, 26, 0.72f), C(176, 141, 76, 0.35f), 1.5f);
                string hintText = heldDisk > 0
                    ? "←→ / A D 选择立柱　·　Enter / 空格 放下　·　右键 取消　·　Esc 暂停"
                    : "←→ / A D 选择立柱　·　Enter / 空格 拿起　·　Esc 暂停";
                Label(600f, 1010f, 720f, 40f, hintText, 18, C(214, 196, 158), TextAnchor.MiddleCenter, FontStyle.Normal, false);
            }
        }

        private string StackNotation(int peg)
        {
            if (pegs[peg].Count == 0) return "空";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < pegs[peg].Count; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(pegs[peg][i]);
            }
            return sb.ToString();
        }

        private void DrawPause()
        {
            RegisterBlock(new Rect(0, 0, RefW, RefH));
            Fill(new Rect(0, 0, RefW, RefH), C(3, 9, 11, 0.76f));
            Rect panel = new Rect(610f, 250f, 700f, 560f);
            DrawPanel(panel, C(9, 23, 25, 0.97f), C(178, 143, 78, 0.82f), 2f);
            Label(650f, 282f, 620f, 64f, "时 砂 暂 歇", 52, Gold, TextAnchor.MiddleCenter, FontStyle.Bold, false);
            Label(650f, 350f, 620f, 30f, "暂停期间不计时；手中齿环已送回原位。", 22, Muted, TextAnchor.MiddleCenter, FontStyle.Normal, false);
            Label(650f, 384f, 620f, 24f, "时砂剩余 " + FormatTime(remaining) + "　·　第 " + attempt + " 次尝试", 18, Muted, TextAnchor.MiddleCenter, FontStyle.Normal, false);

            if (Button(new Rect(760f, 428f, 400f, 62f), "继续挑战", ButtonKind.Primary, true, 27))
            {
                ResumePause();
                return;
            }
            if (Button(new Rect(760f, 504f, 400f, 60f), "重置星盘", ButtonKind.Secondary, true, 25))
            {
                ResetFromPause();
                return;
            }
            if (Button(new Rect(760f, 578f, 400f, 56f), "退出体验", ButtonKind.Danger, true, 24))
            {
                QuitGame();
                return;
            }
            Label(650f, 654f, 620f, 24f, "↑↓ / W S 选择　·　Enter / 空格 确认　·　Esc 继续", 18, Muted, TextAnchor.MiddleCenter, FontStyle.Normal, false);
        }

        private void DrawWon()
        {
            RegisterBlock(new Rect(0, 0, RefW, RefH));
            Fill(new Rect(0, 0, RefW, RefH), C(3, 9, 11, 0.78f));
            Rect panel = new Rect(420f, 110f, 1080f, 860f);
            DrawPanel(panel, C(9, 23, 25, 1f), C(215, 180, 106, 0.88f), 2f);
            DrawPanel(new Rect(panel.x + 14f, panel.y + 14f, panel.width - 28f, panel.height - 28f), new Color(0f, 0f, 0f, 0f), C(215, 180, 106, 0.22f), 1f);

            Label(460f, 132f, 1000f, 66f, "岁 门 已 开", 58, Gold, TextAnchor.MiddleCenter, FontStyle.Bold, false);
            Label(460f, 202f, 1000f, 30f, "齿轮归羊 · 岁序归位 · 羊年之门为你而开", 24, Ivory, TextAnchor.MiddleCenter, FontStyle.Normal, false);

            string stars = new string('★', Mathf.Clamp(finalStars, 0, 3)) + new string('☆', 3 - Mathf.Clamp(finalStars, 0, 3));
            Label(460f, 242f, 1000f, 48f, stars + "　" + finalRank, 44, Gold, TextAnchor.MiddleCenter, FontStyle.Bold, false);
            Label(460f, 292f, 1000f, 26f, finalRankNote, 20, Muted, TextAnchor.MiddleCenter, FontStyle.Normal, false);

            Rect statRect = new Rect(600f, 330f, 720f, 140f);
            DrawPanel(statRect, C(13, 31, 33, 1f), C(72, 100, 98, 0.65f), 1.5f);
            Label(628f, 344f, 300f, 40f, "用时　" + FormatTime(finalElapsed), 25, Ivory, TextAnchor.MiddleLeft, FontStyle.Normal, false);
            Label(930f, 344f, 360f, 40f, "步数　" + finalMoves + "（最少 " + HanoiRules.MinMoves + "）", 25, Ivory, TextAnchor.MiddleLeft, FontStyle.Normal, false);
            Label(628f, 404f, 300f, 40f, "违规　" + finalViolations + " 次", 25, finalViolations == 0 ? Mint : Ivory, TextAnchor.MiddleLeft, FontStyle.Normal, false);

            Label(460f, 482f, 1000f, 26f, "岁序金印已为你停留：真正的宝物，是被重新点亮的光阴。", 21, C(228, 214, 184), TextAnchor.MiddleCenter, FontStyle.Normal, false);
            Label(460f, 510f, 1000f, 28f, "羊年将至，岁启新章——愿你三阳开泰，四时和顺，阖家安康，诸事顺遂。", 21, C(255, 214, 138), TextAnchor.MiddleCenter, FontStyle.Bold, false);

            // ---- change difficulty directly from the result panel (clicking a tier starts a fresh round)
            Label(489f, 552f, 942f, 28f, "更 改 难 度（点选即以此难度开启新一局）", 21, Gold, TextAnchor.MiddleCenter, FontStyle.Bold, false);
            int chosenDifficulty;
            DrawDifficultyPicker(489f, 586f, 222f, 18f, out chosenDifficulty);
            if (chosenDifficulty > 0)
            {
                ChangeDifficultyAndRestart(chosenDifficulty);
                return;
            }
            Label(489f, 646f, 942f, 26f, DifficultySummary("#d7b46a"),
                19, Muted, TextAnchor.MiddleCenter, FontStyle.Normal, false);

            if (Button(new Rect(680f, 686f, 560f, 56f), "再玩一次 · " + HanoiRules.DifficultyName(numDisks) + " " + numDisks + " 环", ButtonKind.Primary, true, 25))
            {
                ReplayAfterWon();
                return;
            }
            if (Button(new Rect(680f, 752f, 560f, 50f), "继续观赏", ButtonKind.Secondary, true, 24))
            {
                ContinueViewing();
                return;
            }
            if (Button(new Rect(680f, 812f, 560f, 46f), "退出体验", ButtonKind.Danger, true, 22))
            {
                QuitGame();
                return;
            }
            Label(460f, 874f, 1000f, 24f, "↑↓ / W S 选择　·　Enter / 空格 确认　·　继续观赏会收起面板，之后按 Enter 重新打开", 17, Muted, TextAnchor.MiddleCenter, FontStyle.Normal, false);
        }

        private void DrawLost()
        {
            RegisterBlock(new Rect(0, 0, RefW, RefH));
            Fill(new Rect(0, 0, RefW, RefH), C(3, 9, 11, 0.80f));
            Rect panel = new Rect(460f, 150f, 1000f, 780f);
            DrawPanel(panel, C(10, 22, 24, 1f), C(170, 108, 96, 0.85f), 2f);
            Label(500f, 176f, 920f, 62f, "时 砂 已 尽", 54, Danger, TextAnchor.MiddleCenter, FontStyle.Bold, false);
            Label(500f, 242f, 920f, 30f, "星盘已自动复位 · 可调整难度后再试一次", 24, Ivory, TextAnchor.MiddleCenter, FontStyle.Normal, false);

            Rect statRect = new Rect(600f, 290f, 720f, 140f);
            DrawPanel(statRect, C(15, 29, 31, 1f), C(84, 72, 68, 0.65f), 1.5f);
            Label(628f, 304f, 300f, 40f, "用时　" + FormatTime(finalElapsed), 25, Ivory, TextAnchor.MiddleLeft, FontStyle.Normal, false);
            Label(930f, 304f, 360f, 40f, "步数　" + finalMoves, 25, Ivory, TextAnchor.MiddleLeft, FontStyle.Normal, false);
            Label(628f, 364f, 300f, 40f, "违规　" + finalViolations + " 次", 25, Ivory, TextAnchor.MiddleLeft, FontStyle.Normal, false);

            Label(500f, 442f, 920f, 26f, "失败是唯一失利条件；违规与取消都不会直接判负。", 20, Muted, TextAnchor.MiddleCenter, FontStyle.Normal, false);

            // ---- change difficulty directly from the result panel (clicking a tier starts a fresh round)
            Label(501f, 484f, 918f, 28f, "更 改 难 度（点选即以此难度重新挑战）", 21, Gold, TextAnchor.MiddleCenter, FontStyle.Bold, false);
            int chosenDifficulty;
            DrawDifficultyPicker(501f, 518f, 216f, 18f, out chosenDifficulty);
            if (chosenDifficulty > 0)
            {
                ChangeDifficultyAndRestart(chosenDifficulty);
                return;
            }
            Label(501f, 578f, 918f, 26f, DifficultySummary("#d7b46a"),
                19, Muted, TextAnchor.MiddleCenter, FontStyle.Normal, false);

            if (Button(new Rect(680f, 626f, 560f, 58f), "再试一次 · " + HanoiRules.DifficultyName(numDisks) + " " + numDisks + " 环", ButtonKind.Primary, true, 25))
            {
                RetryAfterLost();
                return;
            }
            if (Button(new Rect(680f, 696f, 560f, 50f), "退出体验", ButtonKind.Danger, true, 23))
            {
                QuitGame();
                return;
            }
            Label(500f, 764f, 920f, 24f, "↑↓ / W S 选择　·　Enter / 空格 确认　·　换难度或重试都不会重播开场", 17, Muted, TextAnchor.MiddleCenter, FontStyle.Normal, false);
        }

        private void DrawToast()
        {
            // All transient toast boxes are removed; only the top time panel remains.
            return;
        }

        private static string FormatTime(float seconds)
        {
            int total = Mathf.CeilToInt(Mathf.Max(0f, seconds));
            return (total / 60).ToString("00") + ":" + (total % 60).ToString("00");
        }

        // ================================================================== DEBUG / AUTOMATION (only via command line)
        private void DebugPlaceAt(int peg)
        {
            if (heldDisk <= 0) return;
            candidatePeg = peg;
            candidateLegal = peg >= 0 && peg != heldFrom && HanoiRules.CanPlace(heldDisk, pegs[peg]);
            ReleaseHeldAtCandidate();
        }

        private void DebugAutoSolveToEnd()
        {
            int guard = 0;
            while (!HanoiRules.IsSolved(pegs) && guard++ < 400)
            {
                HanoiRules.Move mv;
                if (!HanoiRules.TryGetNextMove(pegs, out mv)) break;
                if (!TryPickDisk(mv.Disk)) break;
                DebugPlaceAt(mv.To);
            }
        }

        private IEnumerator DebugSmokeRoutine(string outPath)
        {
            StringBuilder log = new StringBuilder();
            int failures = 0;

            Action<bool, string> check = (condition, name) =>
            {
                if (!condition) failures++;
                string line = (condition ? "PASS " : "FAIL ") + name;
                log.AppendLine(line);
                Debug.Log("[MVP][SMOKE] " + line);
            };

            yield return null;

            string report;
            bool rulesOk = HanoiRules.SelfTest(out report);
            log.AppendLine(report);
            check(rulesOk, "HanoiRules.SelfTest (all " + HanoiRules.DiskCount + " disks / 3^" + HanoiRules.DiskCount + " states)");

            var testStacks = HanoiRules.CreateInitialStacks();
            int steps = 0;
            HanoiRules.Move next;
            while (!HanoiRules.IsSolved(testStacks) && steps < 400 && HanoiRules.TryGetNextMove(testStacks, out next))
            {
                check(HanoiRules.TryApplyMove(testStacks, next.Disk, next.From, next.To), "optimal path step " + (steps + 1) + " legal");
                steps++;
            }
            check(HanoiRules.IsSolved(testStacks) && steps == HanoiRules.MinMoves, "optimal path length == " + HanoiRules.MinMoves);

            float TL = HanoiRules.TimeLimitSeconds;
            float t1 = TL * 0.5f, t2 = TL * 0.75f;
            string rank; string note;
            check(HanoiRules.EvaluateRank(t1, 0, out rank, out note) == 3 && rank == "天工", "rank: within half-time/0 violations => 3 stars");
            check(HanoiRules.EvaluateRank(t1 + 0.1f, 0, out rank, out note) == 2 && rank == "巧手", "rank: just over half-time => 2 stars");
            check(HanoiRules.EvaluateRank(t2, 2, out rank, out note) == 2 && rank == "巧手", "rank: within 3/4-time/2 violations => 2 stars");
            check(HanoiRules.EvaluateRank(t2 + 0.1f, 0, out rank, out note) == 1 && rank == "入门", "rank: over 3/4-time => 1 star");
            check(HanoiRules.EvaluateRank(t1, 3, out rank, out note) == 1 && rank == "入门", "rank: 3 violations => 1 star");

            // ---- invalid actions + clean solve
            BeginFromIntro();
            check(phase == Phase.AwaitStart, "BeginFromIntro -> AwaitStart");
            bool sizeLadderOk = true;
            for (int d = 1; d <= HanoiRules.MaxDisks; d++)
            {
                sizeLadderOk &= diskTf[d] != null && diskTf[d].localScale == Vector3.one;
                if (d < HanoiRules.MaxDisks) sizeLadderOk &= RingTipR[d] < RingBodyR[d + 1];
            }
            for (int p = 0; p < 3; p++) sizeLadderOk &= Mathf.Abs(PegZOff[p]) < 1e-5f;
            check(sizeLadderOk, "ring size ladder strictly separated, constant scale 1, equal column depth");
            check(pegs[0].Count == numDisks && pegs[0][0] == numDisks && pegs[0][numDisks - 1] == 1 && pegs[1].Count == 0 && pegs[2].Count == 0,
                "initial: all " + numDisks + " rings sleeved on starting column A (largest at bottom)");
            check(!timerRunning && Mathf.Abs(remaining - HanoiRules.TimeLimitSeconds) < 0.001f, "timer not running before first pick");

            int v0 = violations;
            TryPickDisk(3);
            check(violations == v0 + 1 && heldDisk == 0 && phase == Phase.AwaitStart, "reject non-top disk, +1 violation, timer not started");

            check(TryPickDisk(1), "pick top disk 1");
            check(phase == Phase.Playing && timerRunning && heldDisk == 1, "first valid pick starts timer and enters Playing");

            DebugPlaceAt(2);
            check(pegs[2].Count == 1 && pegs[2][0] == 1 && heldDisk == 0, "legal move: disk 1 A -> C");

            check(TryPickDisk(2), "pick disk 2 from A");
            v0 = violations;
            DebugPlaceAt(2);
            check(violations == v0 + 1 && pegs[2].Count == 1 && pegs[2][0] == 1 && heldDisk == 0, "reject larger-on-smaller, +1 violation, stacks unchanged");
            check(HanoiRules.FindDiskPeg(pegs, 2) == 0, "rejected disk 2 stays on A");

            check(TryPickDisk(2), "pick disk 2 again");
            v0 = violations;
            DebugPlaceAt(0);
            check(violations == v0 && HanoiRules.FindDiskPeg(pegs, 2) == 0, "same-peg cancel: no violation");

            HanoiRules.Move expected;
            HanoiRules.TryGetNextMove(pegs, out expected);

            int movesBeforeSolve = moves;
            DebugAutoSolveToEnd();
            check(pegs[1].Count == numDisks && pegs[1][0] == numDisks && pegs[1][numDisks - 1] == 1 && pegs[0].Count == 0 && pegs[2].Count == 0, "solved state: all " + numDisks + " disks on B, largest at bottom");
            check(phase == Phase.Unlocking, "solved -> Unlocking");
            check(sealBroken, "seal-break triggered on the final placement");
            check(moves == movesBeforeSolve + expected.RemainingMoves, "move count continues from partial round");

            check(chainPieces.Count >= 80, "chains built around the ram (" + chainPieces.Count + " links/pieces)");
            yield return new WaitForSecondsRealtime(0.30f);
            check(eyeBeams[0] != null && eyeBeams[0].gameObject.activeSelf && eyeBeams[1].gameObject.activeSelf, "awakened ram fires both eye light beams");
            yield return new WaitForSecondsRealtime(0.30f);
            check(ChainBrokenCount() == chainPieces.Count, "eye beams tear every chain piece loose");
            yield return new WaitForSecondsRealtime(0.45f);
            check(sealBurstStarted, "gate seal shatters after the chains are torn");

            float deadline = Time.unscaledTime + UnlockDuration + 1.5f;
            while (phase == Phase.Unlocking && Time.unscaledTime < deadline) yield return null;
            check(phase == Phase.Won && resultPanelVisible, "Unlocking -> Won and result panel visible");
            bool scaleStableAfterRush = true;
            for (int d = 1; d <= numDisks; d++) scaleStableAfterRush &= diskTf[d].localScale == Vector3.one;
            check(scaleStableAfterRush, "ring scale stays 1 through pick/place/unlock rush");
            check(finalStars >= 1 && !string.IsNullOrEmpty(finalRank), "win snapshot has rank");

            ContinueViewing();
            check(!resultPanelVisible && resultDismissed, "ContinueViewing hides result panel");
            ReopenResult();
            check(resultPanelVisible && !resultDismissed, "ReopenResult restores panel");

            ReplayAfterWon();
            check(phase == Phase.AwaitStart && moves == 0 && violations == 0 && Mathf.Abs(remaining - HanoiRules.TimeLimitSeconds) < 0.001f, "Replay resets stats and timer");
            check(pegs[0].Count == numDisks && pegs[1].Count == 0 && pegs[2].Count == 0, "Replay resets board");
            check(ChainBrokenCount() == 0 && !eyeBeams[0].gameObject.activeSelf && !sealBurstStarted, "Replay restores chains, eyes and seal");

            // ---- result panel difficulty switch (Won: keyboard dispatch of the four tier buttons)
            phase = Phase.Won;
            resultPanelVisible = true;
            resultDismissed = false;
            ConfirmMenuButton(2); // 挑战 · 6 环
            check(phase == Phase.AwaitStart && numDisks == 6 && HanoiRules.DiskCount == 6 && HanoiRules.MinMoves == 63
                && Mathf.Abs(HanoiRules.TimeLimitSeconds - 300f) < 0.001f && Mathf.Abs(remaining - 300f) < 0.001f,
                "Won panel difficulty switch -> 挑战 (6 rings, 63 min moves, 300 s)");
            check(moves == 0 && violations == 0 && pegs[0].Count == 6 && pegs[0][0] == 6 && pegs[0][5] == 1
                && diskTf[6].gameObject.activeSelf && !diskTf[7].gameObject.activeSelf,
                "difficulty switch resets stats/board and ring visibility");

            // ---- timeout path
            check(TryPickDisk(1), "pick disk 1 for timeout test");
            remaining = 0.02f;
            yield return new WaitForSecondsRealtime(0.25f);
            check(phase == Phase.Lost, "timer expiry -> Lost");
            check(heldDisk == 0, "held disk cancelled on timeout");
            yield return new WaitForSecondsRealtime(1.15f);
            check(boardAutoReset && pegs[0].Count == numDisks && pegs[1].Count == 0 && pegs[2].Count == 0, "Lost auto-resets board");
            check(resultPanelVisible, "Lost result panel appears");

            RetryAfterLost();
            check(phase == Phase.AwaitStart && moves == 0 && violations == 0 && Mathf.Abs(remaining - HanoiRules.TimeLimitSeconds) < 0.001f, "Retry resets stats and timer");

            // ---- result panel difficulty switch (Lost: keyboard dispatch of the four tier buttons)
            phase = Phase.Lost;
            resultPanelVisible = true;
            ConfirmMenuButton(3); // 极限 · 7 环
            check(phase == Phase.AwaitStart && numDisks == 7 && HanoiRules.DiskCount == 7 && HanoiRules.MinMoves == 127
                && Mathf.Abs(HanoiRules.TimeLimitSeconds - 420f) < 0.001f && pegs[0].Count == 7
                && diskTf[7].gameObject.activeSelf, "Lost panel difficulty switch -> 极限 (7 rings, 127 min moves, 420 s)");
            phase = Phase.Lost;
            resultPanelVisible = true;
            ConfirmMenuButton(0); // 简单 · 4 环
            check(numDisks == 4 && HanoiRules.MinMoves == 15 && Mathf.Abs(HanoiRules.TimeLimitSeconds - 150f) < 0.001f
                && pegs[0].Count == 4 && !diskTf[5].gameObject.activeSelf, "Lost panel difficulty switch back -> 简单 (4 rings)");

            // ---- pause / resume
            yield return null;
            check(TryPickDisk(1), "pick disk 1 before pause");
            float before = remaining;
            PauseGame();
            check(paused && heldDisk == 0, "pause cancels held disk");
            yield return new WaitForSecondsRealtime(0.25f);
            check(Mathf.Abs(remaining - before) < 0.03f, "pause freezes timer");
            ResumePause();
            yield return new WaitForSecondsRealtime(0.20f);
            check(!paused && remaining < before - 0.05f, "resume continues timer");

            log.AppendLine(failures == 0 ? "RESULT: ALL PASS" : "RESULT: " + failures + " FAILURE(S)");
            Debug.Log("[MVP][SMOKE] " + (failures == 0 ? "ALL PASS" : failures + " FAILURE(S)"));
            try
            {
                if (string.IsNullOrEmpty(outPath)) outPath = Path.Combine(Application.persistentDataPath, "mvp_smoke_result.txt");
                string dir = Path.GetDirectoryName(outPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(outPath, log.ToString(), Encoding.UTF8);
                Debug.Log("[MVP][SMOKE] report written: " + outPath);
            }
            catch (Exception e)
            {
                Debug.LogError("[MVP][SMOKE] failed to write report: " + e);
                failures++;
            }

            yield return new WaitForSecondsRealtime(0.2f);
            Application.Quit(failures == 0 ? 0 : 1);
        }

        private IEnumerator CaptureShot(string path)
        {
            ScreenCapture.CaptureScreenshot(path, 1);
            yield return null;
            yield return new WaitForEndOfFrame();
            yield return null;
        }

        private IEnumerator DebugShotRoutine(string dir)
        {
            Directory.CreateDirectory(dir);
            yield return new WaitForSecondsRealtime(0.8f); // splash clears; ram is still a tiny speck emerging from the planet
            yield return CaptureShot(Path.Combine(dir, "01_intro_ufo.png"));   // UFO flying + ram emerging as a growing speck
            yield return new WaitForSecondsRealtime(2.0f); // ram grows toward its fleeing position
            SetIntroStage(IntroStage.Flee);
            yield return new WaitForSecondsRealtime(1.3f);
            yield return CaptureShot(Path.Combine(dir, "01b_flee.png"));       // ram fleeing, UFO chasing
            SetIntroStage(IntroStage.Seize);
            yield return new WaitForSecondsRealtime(0.7f);
            yield return CaptureShot(Path.Combine(dir, "01c_seize.png"));      // chains surging onto the ram
            SetIntroStage(IntroStage.Parchment);
            yield return new WaitForSecondsRealtime(0.4f);
            yield return CaptureShot(Path.Combine(dir, "01d_parchment.png"));  // parchment + difficulty + 破 button

            // ---- verify 7-ring (极限) difficulty layout
            ApplyDifficulty(7);
            BeginFromIntro();
            yield return new WaitForSecondsRealtime(1.95f);
            yield return CaptureShot(Path.Combine(dir, "01e_seven_rings.png")); // 7 rings stacked on column A

            // reset to default 4-ring for the rest of the sequence
            ApplyDifficulty(4);
            BeginFromIntro();
            yield return new WaitForSecondsRealtime(1.95f); // camera pushes in from the wide hall shot to the columns and rings
            TryPickDisk(1);
            DebugPlaceAt(2);
            yield return new WaitForSecondsRealtime(0.75f);
            TryPickDisk(2);
            DebugPlaceAt(1);
            yield return new WaitForSecondsRealtime(0.75f);
            TryPickDisk(1);
            DebugPlaceAt(1);
            yield return new WaitForSecondsRealtime(1.85f); // let the seating animation and toast settle
            yield return CaptureShot(Path.Combine(dir, "02_play.png"));

            DebugAutoSolveToEnd();
            yield return new WaitForSecondsRealtime(0.26f); // eyes blazing, beams just leaving the eyes, chains still bound
            yield return CaptureShot(Path.Combine(dir, "03_awaken.png"));
            yield return new WaitForSecondsRealtime(0.13f); // beams hit the face chains: links bursting outward
            yield return CaptureShot(Path.Combine(dir, "04_chains_torn.png"));
            yield return new WaitForSecondsRealtime(0.42f); // gate seal shattering + shockwave
            yield return CaptureShot(Path.Combine(dir, "05_seal_burst.png"));

            float deadline = Time.unscaledTime + UnlockDuration + 2.5f;
            while (phase == Phase.Unlocking && Time.unscaledTime < deadline) yield return null;
            yield return new WaitForSecondsRealtime(0.6f);
            yield return CaptureShot(Path.Combine(dir, "06_win.png"));

            // ---- lost result panel (difficulty switch + timeout) for layout verification
            ChangeDifficultyAndRestart(4);
            TryPickDisk(1);
            remaining = 0.02f;
            yield return new WaitForSecondsRealtime(1.45f);
            yield return CaptureShot(Path.Combine(dir, "06b_lost.png"));

            Debug.Log("[MVP][SHOTS] done -> " + dir);
            Application.Quit(0);
        }
    }
}
