using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Unity.Cinemachine;
using StarterAssets;

/// <summary>
/// Native Unity port of the supplied Game Settings Menu HTML. The HTML is used
/// as the layout/behaviour reference; no runtime browser or external web view is used.
/// </summary>
[DefaultExecutionOrder(-900)]
public sealed class LastPawnSettingsMenu : MonoBehaviour
{
    private const string Pref = "LastPawn.Settings.HTMLPort.";
    private static LastPawnSettingsMenu instance;
    public static bool IsPaused => instance != null && instance.paused;
    public static float DifficultyDamageMultiplier { get; private set; } = 1f;

    private enum Kind { Section, Slider, Toggle, Choice, Key, Info }
    private sealed class Definition
    {
        public string key, label, hint, defaultValue;
        public Kind kind;
        public float min, max;
        public string[] options;
        public bool supported = true;
        public Definition(string k, string l, Kind t, string d, string h = "", float mn = 0f, float mx = 100f, string[] opts = null, bool ok = true)
        { key=k; label=l; kind=t; defaultValue=d; hint=h; min=mn; max=mx; options=opts; supported=ok; }
    }

    [Serializable] private sealed class ExportEntry { public string key; public string value; }
    [Serializable] private sealed class ExportData { public List<ExportEntry> settings = new List<ExportEntry>(); }

    private readonly Dictionary<string, string> working = new Dictionary<string, string>();
    private readonly Dictionary<string, string> saved = new Dictionary<string, string>();
    private readonly Dictionary<string, string> defaults = new Dictionary<string, string>();
    private readonly List<Definition> definitions = new List<Definition>();
    private readonly Dictionary<string, List<Definition>> tabs = new Dictionary<string, List<Definition>>();
    private readonly Dictionary<ParticleSystem, int> particleDefaults = new Dictionary<ParticleSystem, int>();
    private readonly Dictionary<AudioSource, float> audioDefaults = new Dictionary<AudioSource, float>();
    private readonly Dictionary<CanvasScaler, Vector2> scalerDefaults = new Dictionary<CanvasScaler, Vector2>();
    private readonly Dictionary<string, Button> tabButtons = new Dictionary<string, Button>();

    private Canvas canvas;
    private GameObject root, mainContent, navRoot, previewRoot, modalRoot;
    private CanvasGroup menuGroup;
    private Text statusText, previewInfo;
    private string activeTab = "Video";
    private bool paused;
    private float previousTimeScale = 1f;
    private bool previousAudioPause;
    private bool previousCursorVisible;
    private CursorLockMode previousCursorLock;
    private readonly List<Behaviour> pausedBehaviours = new List<Behaviour>();
    private readonly List<bool> priorEnabled = new List<bool>();
    private PlayerInput playerInput;
    private PlayerInput overridesLoadedFor;
    private Font uiFont;
    private Volume settingsVolume;
    private VolumeProfile settingsProfile;
    private ColorAdjustments colorAdjustments;
    private FilmGrain filmGrain;
    private ChromaticAberration chromaticAberration;
    private DepthOfField depthOfField;
    private Coroutine countdownRoutine;
    private Dictionary<string, string> displayRevertSnapshot;
    private Text countdownText;
    private InputField importField;
    private GameObject importModal;
    private Text fpsText;
    private float fpsAccum;
    private int fpsFrames;
    private float fpsUpdateAt;
    private Text crosshairText;
    private Text hudCrosshairText;
    private bool importMode;
    private bool backgroundPausedAudio;
    private bool audioPauseBeforeFocus;

    private static readonly Color Bg = new Color(0.043f, 0.086f, 0.114f, 1f);
    private static readonly Color Panel = new Color(0.067f, 0.125f, 0.16f, 0.98f);
    private static readonly Color Row = new Color(0.086f, 0.157f, 0.19f, 1f);
    private static readonly Color Edge = new Color(0.20f, 0.31f, 0.37f, 1f);
    private static readonly Color Gold = new Color(0.78f, 0.61f, 0.32f, 1f);
    private static readonly Color TextColor = new Color(0.86f, 0.91f, 0.94f, 1f);
    private static readonly Color Dim = new Color(0.49f, 0.59f, 0.64f, 1f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (instance != null) return;
        GameObject go = new GameObject("Last Pawn Settings Menu");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<LastPawnSettingsMenu>();
    }

    private void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
        uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (uiFont == null) uiFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
        BuildDefinitions();
        LoadWorkingValues();
        EnsureEventSystem();
        BuildPostProcessing();
        BuildCanvas();
        ApplySettings();
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        if (countdownRoutine != null) StopCoroutine(countdownRoutine);
        if (paused)
        {
            Time.timeScale = previousTimeScale <= 0f ? 1f : previousTimeScale;
            AudioListener.pause = backgroundPausedAudio ? true : previousAudioPause;
            RestorePausedBehaviours();
            Cursor.visible = previousCursorVisible;
            Cursor.lockState = previousCursorLock;
            LastPawnCameraSettings.UIRequiresUnlockedCursor = false;
        }
        if (instance == this) instance = null;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        EnsureEventSystem();
        FindPlayerInput();
        ApplySettings();
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus && GetBool("bgmute", true) && !backgroundPausedAudio)
        {
            audioPauseBeforeFocus = AudioListener.pause;
            backgroundPausedAudio = true;
            AudioListener.pause = true;
        }
        else if (hasFocus && backgroundPausedAudio)
        {
            bool anotherMenuOpen = paused || LastPawnInventoryUI.IsOpen;
            AudioListener.pause = anotherMenuOpen || audioPauseBeforeFocus;
            backgroundPausedAudio = false;
        }
        if (paused)
        {
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }
    }

    private void Update()
    {
        if (LastPawnInputBindings.PausePressedThisFrame)
        {
            if (paused) Resume();
            else Pause();
        }
        if (paused && playerInput == null) FindPlayerInput();
        UpdateFpsCounter();
    }

    private void BuildDefinitions()
    {
        AddTab("Video",
            Sec("Display"), Choice("res","Resolution","1920x1080",new[]{"1280x720","1600x900","1920x1080","2560x1440","3840x2160"}),
            Choice("win","Window mode","Borderless",new[]{"Fullscreen","Borderless","Windowed"}), Choice("mon","Monitor","Monitor 1",new[]{"Monitor 1","Monitor 2"},false),
            Tog("vsync","VSync","true","Prevents screen tearing"), Choice("fps","Frame cap","60",new[]{"30","60","120","144","240","Unlimited"}),
            Sl("scale","Render scale","100",50,150,"Lower values trade sharpness for performance"), Sl("fov","Field of view","90",60,120,"First-person camera field of view"),
            Sec("Quality"), Choice("preset","Quality preset","High",new[]{"Low","Medium","High","Ultra","Custom"}),
            Choice("shadows","Shadows","High",new[]{"Off","Low","Medium","High"}), Choice("textures","Textures","High",new[]{"Low","Medium","High","Ultra"}),
            Choice("aa","Anti-aliasing","Off",new[]{"Off","FXAA","TAA","MSAA 2x","MSAA 4x"}), Sl("viewdist","View distance","80",20,100),
            Tog("ao","Ambient occlusion","true","Not exposed by this URP renderer in the current build",false),
            Choice("reflections","Reflections","High",new[]{"Off","Low","High","Ultra"}), Choice("particles","Particles","High",new[]{"Low","Medium","High","Ultra"}),
            Tog("rt","Ray tracing","false","Requires a ray-tracing renderer and compatible GPU",false),
            Choice("upscaler","Upscaler","Off",new[]{"Off","DLSS","FSR","XeSS"},false), Tog("hdr","HDR","false","HDR output is not configured in the current project",false),
            Sec("Image"), Sl("bright","Brightness","100",50,150), Sl("contrast","Contrast","100",50,150),
            Sec("Effects and comfort"), Tog("mblur","Motion blur","false","No motion-blur renderer feature is installed",false),
            Sl("shake","Camera shake","50",0,100), Sl("bob","Head bob","50",0,100), Tog("grain","Film grain","false"),
            Tog("chroma","Chromatic aberration","false"), Tog("dof","Depth of field","false"),
            Sec("Low-poly and retro"), Sl("pixel","Pixelation","0",0,8,"Not available without a custom render pass",false),
            Tog("outline","Outline shader","false","No outline renderer feature is installed",false), Tog("crt","CRT filter","false","No CRT overlay is shipped in this build",false),
            Tog("dither","Dithering","false","No dithering renderer feature is installed",false));

        AddTab("Controls",
            Sec("Mouse and camera"), Sl("sensx","Sensitivity X","40",1,100), Sl("sensy","Sensitivity Y","40",1,100),
            Tog("invy","Invert Y axis","false"), Tog("msmooth","Mouse smoothing","false","Stored for future input smoothing; current mouse look is raw",false),
            Tog("maccel","Mouse acceleration","false","Not exposed by the current Input System action setup",false),
            Sec("Gamepad"), Sl("dead","Stick dead zone","10",0,40,"No active gamepad stick action in this build",false), Sl("trig","Trigger sensitivity","50",0,100,"No active gamepad trigger action in this build",false),
            Sl("vib","Vibration","70",0,100,"No gamepad rumble events are currently used",false), Sl("aimassist","Aim assist","50",0,100,"Aim assist is not implemented in this first-person build",false),
            Choice("layout","Button layout","Default",new[]{"Default","Southpaw","Legacy","Custom"},false),
            Sec("Actions"), Choice("sprintm","Sprint","Hold",new[]{"Hold","Toggle"}),
            Choice("crouchm","Crouch","Toggle",new[]{"Hold","Toggle"},false), Choice("aimm","Aim","Hold",new[]{"Hold","Toggle"},false),
            Sec("Key bindings - select a key, then press a new one"),
            Key("k_fwd","Move forward","Move","up"), Key("k_back","Move backward","Move","down"), Key("k_left","Move left","Move","left"), Key("k_right","Move right","Move","right"),
            Key("k_jump","Jump","Jump"), Key("k_sprint","Sprint","Sprint"), Key("k_crouch","Crouch","","",false),
            Key("k_attack","Attack","Attack"), Key("k_dodge","Dodge","Dodge"), Key("k_dash","Dash","Dash"),
            Key("k_use","Interact","Interact"), Key("k_reload","Reload","","",false), Key("k_inv","Inventory","Inventory"), Key("k_map","Map","Map"), Key("k_pause","Pause","Pause"));

        AddTab("Audio",
            Sec("Volume"), Sl("v_master","Master","80",0,100), Sl("v_music","Music","60",0,100), Sl("v_sfx","Sound effects","80",0,100),
            Sl("v_voice","Voice and dialogue","90",0,100), Sl("v_amb","Ambient","70",0,100), Sl("v_ui","Interface","50",0,100),
            Sec("Output"), Choice("out","Output mode","Headphones",new[]{"Stereo","Headphones","5.1 Surround","7.1 Surround"},false),
            Tog("spatial","Spatial audio","true","Spatialisation is not routed through an audio mixer in this build",false),
            Tog("night","Night mode (compressed range)","false","Dynamic-range compression is not configured",false), Tog("bgmute","Mute when window is unfocused","true"));

        AddTab("Gameplay",
            Choice("diff","Difficulty","Normal",new[]{"Story","Easy","Normal","Hard","Nightmare"}),
            Choice("autosave","Auto-save","On checkpoints",new[]{"Off","Every 5 min","Every 10 min","On checkpoints"},false),
            Tog("hints","Tutorial hints","true","Existing tutorial and key prompts are deliberately left unchanged",false), Sl("camdist","Camera distance","5",1,10,"This build is first-person; camera distance is fixed",false),
            Tog("autocenter","Auto-center camera","true","No auto-center camera routine is configured",false),
            Tog("dmgnum","Floating damage numbers","true","Damage number UI is not present in this build",false),
            Tog("autopick","Auto-pickup loot","false","World loot currently uses the existing interaction prompt",false),
            Sec("Crosshair"), Choice("xstyle","Style","Cross",new[]{"Dot","Cross","Circle","Chevron"}),
            Sl("xsize","Size","16",4,40), Choice("xcol","Color","White",new[]{"White","Green","Cyan","Red","Yellow"}),
            Choice("lang","Language","English",new[]{"English","Deutsch","Français","Español","日本語","中文"},false));

        AddTab("Accessibility",
            Sec("Subtitles"), Tog("subs","Subtitles","true","No dialogue/subtitle source exists in this build",false),
            Sl("subsize","Subtitle size","100",50,200,"Requires a subtitle source",false), Sl("subbg","Subtitle background","60",0,100,"Requires a subtitle source",false),
            Tog("subname","Show speaker names","true","Requires a subtitle source",false),
            Sec("Visibility"), Sl("uiscale","Interface scale","100",50,150), Sl("textscale","Text size","100",80,200,"Text scaling is not separated from overall HUD scale",false),
            Tog("hicon","High-contrast interface","false","A dedicated high-contrast theme is not configured",false), Choice("cblind","Colorblind filter","Off",new[]{"Off","Protanopia","Deuteranopia","Tritanopia"},false),
            Sec("Input assistance"), Tog("holdalt","Replace button holds with taps","false","Hold/tap alternatives are not implemented for current actions",false),
            Tog("qte","Auto-complete quick-time events","false","No quick-time event system exists in this build",false), Tog("tts","Read menus aloud (text-to-speech)","false","Platform text-to-speech is not configured",false));

        AddTab("Interface",
            Tog("h_mini","Minimap","true","Existing map is deliberately left unchanged",false), Tog("h_health","Health bar","true"), Tog("h_quest","Quest tracker","true","No quest tracker is currently present",false),
            Tog("h_dmgind","Damage direction indicators","true","No damage direction UI is currently present",false),
            Sl("hudop","HUD opacity","100",10,100), Sl("hudscale","HUD scale","100",50,150),
            Tog("h_fps","Show FPS counter","false"), Tog("h_ping","Show ping","false","This is a single-player build with no network ping",false));

        for (int i = 0; i < definitions.Count; i++) defaults[definitions[i].key] = definitions[i].defaultValue;
    }

    private void AddTab(string name, params Definition[] items)
    {
        List<Definition> list = new List<Definition>(items);
        tabs[name] = list;
        definitions.AddRange(list);
    }
    private static Definition Sec(string label) { return new Definition("",label,Kind.Section,""); }
    private static Definition Sl(string k,string l,string d,float min,float max,string hint="",bool ok=true) { return new Definition(k,l,Kind.Slider,d,hint,min,max,null,ok); }
    private static Definition Tog(string k,string l,string d,string hint="",bool ok=true) { return new Definition(k,l,Kind.Toggle,d,hint,0,1,null,ok); }
    private static Definition Choice(string k,string l,string d,string[] opts,bool ok=true) { return new Definition(k,l,Kind.Choice,d,"",0,0,opts,ok); }
    private static Definition Key(string k,string l,string action,string part="",bool ok=true) { return new Definition(k,l,Kind.Key,action + "|" + part,"Click to rebind",0,0,null,ok); }

    private void LoadWorkingValues()
    {
        for (int i = 0; i < definitions.Count; i++)
        {
            Definition d = definitions[i]; if (d.kind == Kind.Section || string.IsNullOrEmpty(d.key)) continue;
            string value = PlayerPrefs.GetString(Pref + d.key, d.defaultValue);
            working[d.key] = value; saved[d.key] = value;
        }
    }

    private void EnsureEventSystem()
    {
        EventSystem system = EventSystem.current;
        if (system == null) system = FindFirstObjectByType<EventSystem>();
        if (system == null)
        {
            GameObject go = new GameObject("Last Pawn Settings EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            DontDestroyOnLoad(go); system = go.GetComponent<EventSystem>();
        }
        InputSystemUIInputModule module = system.GetComponent<InputSystemUIInputModule>();
        if (module == null) module = system.gameObject.AddComponent<InputSystemUIInputModule>();
        BaseInputModule[] modules = system.GetComponents<BaseInputModule>();
        for (int i = 0; i < modules.Length; i++) if (modules[i] != null && modules[i] != module) modules[i].enabled = false;
        module.enabled = true; if (module.actionsAsset == null) module.AssignDefaultActions();
    }

    private void BuildPostProcessing()
    {
        GameObject volumeObject = new GameObject("Last Pawn Settings Post Processing");
        DontDestroyOnLoad(volumeObject);
        settingsVolume = volumeObject.AddComponent<Volume>();
        settingsVolume.isGlobal = true; settingsVolume.priority = 2000f; settingsVolume.weight = 1f;
        settingsProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        colorAdjustments = settingsProfile.Add<ColorAdjustments>(true);
        filmGrain = settingsProfile.Add<FilmGrain>(true);
        chromaticAberration = settingsProfile.Add<ChromaticAberration>(true);
        depthOfField = settingsProfile.Add<DepthOfField>(true);
        settingsVolume.sharedProfile = settingsProfile;
        Camera cam = Camera.main;
        if (cam != null)
        {
            UniversalAdditionalCameraData data = cam.GetComponent<UniversalAdditionalCameraData>();
            if (data != null) data.renderPostProcessing = true;
        }
    }

    private void BuildCanvas()
    {
        GameObject canvasObject = new GameObject("Last Pawn HTML Port Settings Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        DontDestroyOnLoad(canvasObject);
        canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 5000;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1600f, 900f); scaler.matchWidthOrHeight = 0.5f;
        root = MakePanel(canvas.transform, "Settings Root", new Color(0.01f,0.02f,0.028f,0.82f)); Stretch(root.GetComponent<RectTransform>());
        menuGroup = root.AddComponent<CanvasGroup>(); menuGroup.alpha = 0f; menuGroup.interactable = false; menuGroup.blocksRaycasts = false;

        GameObject panel = MakePanel(root.transform,"Settings Main Panel",Panel);
        RectTransform panelRect = panel.GetComponent<RectTransform>(); panelRect.anchorMin = new Vector2(0.025f,0.04f); panelRect.anchorMax = new Vector2(0.975f,0.96f); panelRect.offsetMin = Vector2.zero; panelRect.offsetMax = Vector2.zero;
        Outline outline = panel.AddComponent<Outline>(); outline.effectColor = Edge; outline.effectDistance = new Vector2(1f,1f);
        GameObject topLine = MakePanel(panel.transform,"Gold Top Rule",Gold); RectTransform lr=topLine.GetComponent<RectTransform>(); lr.anchorMin=new Vector2(0,1); lr.anchorMax=new Vector2(1,1); lr.pivot=new Vector2(.5f,1); lr.sizeDelta=new Vector2(0,3); lr.anchoredPosition=Vector2.zero;

        MakeText(panel.transform,"Settings",26,TextAnchor.MiddleLeft,TextColor,new Vector2(18,-12),new Vector2(450,46),new Vector2(0,1),new Vector2(0,1));
        MakeText(panel.transform,"Changes are applied when you press Apply",13,TextAnchor.MiddleRight,Dim,new Vector2(-18,-12),new Vector2(500,36),new Vector2(1,1),new Vector2(1,1));
        GameObject body = new GameObject("Settings Body",typeof(RectTransform)); body.transform.SetParent(panel.transform,false);
        RectTransform br=body.GetComponent<RectTransform>(); br.anchorMin=new Vector2(0,0.105f); br.anchorMax=new Vector2(1,0.88f); br.offsetMin=new Vector2(0,0); br.offsetMax=Vector2.zero;

        navRoot = MakePanel(body.transform,"Navigation",new Color(0,0,0,0)); RectTransform nr=navRoot.GetComponent<RectTransform>(); nr.anchorMin=new Vector2(0,0); nr.anchorMax=new Vector2(0.16f,1); nr.offsetMin=Vector2.zero; nr.offsetMax=Vector2.zero;
        VerticalLayoutGroup navLayout=navRoot.AddComponent<VerticalLayoutGroup>(); navLayout.padding=new RectOffset(0,10,0,0); navLayout.spacing=5; navLayout.childControlHeight=false; navLayout.childForceExpandHeight=false; navLayout.childControlWidth=true; navLayout.childForceExpandWidth=true;
        string[] names={"Video","Controls","Audio","Gameplay","Accessibility","Interface"};
        for(int i=0;i<names.Length;i++)
        {
            string tab=names[i]; Button b=MakeButton(navRoot.transform,tab,()=>ShowTab(tab),new Vector2(0,48));
            b.gameObject.name="Tab - "+tab;
        }

        GameObject center = MakePanel(body.transform,"Settings Content Area",new Color(0,0,0,0)); RectTransform cr=center.GetComponent<RectTransform>(); cr.anchorMin=new Vector2(.165f,0); cr.anchorMax=new Vector2(.735f,1); cr.offsetMin=new Vector2(8,0); cr.offsetMax=new Vector2(-8,0);
        GameObject scrollObj=MakePanel(center.transform,"Settings Scroll",new Color(0.015f,0.035f,0.045f,0.45f)); RectTransform sor=scrollObj.GetComponent<RectTransform>(); Stretch(sor);
        ScrollRect scroll=scrollObj.AddComponent<ScrollRect>(); scroll.horizontal=false; scroll.vertical=true;
        GameObject viewport=MakePanel(scrollObj.transform,"Viewport",new Color(1,1,1,0.01f)); Stretch(viewport.GetComponent<RectTransform>()); viewport.AddComponent<Mask>().showMaskGraphic=false;
        mainContent=new GameObject("Settings Rows",typeof(RectTransform),typeof(VerticalLayoutGroup),typeof(ContentSizeFitter)); mainContent.transform.SetParent(viewport.transform,false);
        RectTransform mcr=mainContent.GetComponent<RectTransform>(); mcr.anchorMin=new Vector2(0,1); mcr.anchorMax=new Vector2(1,1); mcr.pivot=new Vector2(.5f,1); mcr.offsetMin=Vector2.zero; mcr.offsetMax=Vector2.zero;
        VerticalLayoutGroup rows=mainContent.GetComponent<VerticalLayoutGroup>(); rows.padding=new RectOffset(12,12,12,12); rows.spacing=5; rows.childControlHeight=false; rows.childForceExpandHeight=false; rows.childControlWidth=true; rows.childForceExpandWidth=true;
        mainContent.GetComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;
        scroll.viewport=viewport.GetComponent<RectTransform>(); scroll.content=mcr;

        previewRoot=MakePanel(body.transform,"Preview Sidebar",new Color(.035f,.065f,.082f,.72f)); RectTransform pvr=previewRoot.GetComponent<RectTransform>(); pvr.anchorMin=new Vector2(.75f,0); pvr.anchorMax=new Vector2(1,1); pvr.offsetMin=new Vector2(8,0); pvr.offsetMax=new Vector2(-10,0);
        BuildPreview(previewRoot.transform);

        GameObject footer=MakePanel(panel.transform,"Settings Footer",new Color(.035f,.067f,.085f,.8f)); RectTransform fr=footer.GetComponent<RectTransform>(); fr.anchorMin=new Vector2(0,0); fr.anchorMax=new Vector2(1,.095f); fr.offsetMin=Vector2.zero; fr.offsetMax=Vector2.zero;
        HorizontalLayoutGroup footerLayout=footer.AddComponent<HorizontalLayoutGroup>(); footerLayout.padding=new RectOffset(14,14,6,6); footerLayout.spacing=6; footerLayout.childControlHeight=false; footerLayout.childForceExpandHeight=false; footerLayout.childControlWidth=false; footerLayout.childForceExpandWidth=false;
        MakeButton(footer.transform,"Reset tab",ResetTab,new Vector2(100,38)); MakeButton(footer.transform,"Reset all",ResetAll,new Vector2(100,38));
        MakeButton(footer.transform,"Export",ExportSettings,new Vector2(85,38)); MakeButton(footer.transform,"Import",OpenImport,new Vector2(85,38));
        statusText=MakeText(footer.transform,"All changes saved",12,TextAnchor.MiddleCenter,Dim,Vector2.zero,new Vector2(0,38),Vector2.zero,Vector2.one);
        LayoutElement statusLE=statusText.gameObject.AddComponent<LayoutElement>(); statusLE.flexibleWidth=1; statusLE.minWidth=90;
        MakeButton(footer.transform,"Revert",RevertChanges,new Vector2(85,38)); MakeButton(footer.transform,"Apply",ApplyChanges,new Vector2(90,38),true); MakeButton(footer.transform,"Resume",Resume,new Vector2(120,38));

        BuildDisplayModal(panel.transform);
        BuildImportModal(root.transform);
        BuildHudOptions();
        root.SetActive(false);
    }

    private void BuildPreview(Transform parent)
    {
        MakeText(parent,"PREVIEW",13,TextAnchor.MiddleLeft,Gold,new Vector2(12,-8),new Vector2(220,28),new Vector2(0,1),new Vector2(0,1));
        GameObject pv=MakePanel(parent,"Preview Scene",new Color(.19f,.34f,.42f,1)); RectTransform r=pv.GetComponent<RectTransform>(); r.anchorMin=new Vector2(.06f,.60f); r.anchorMax=new Vector2(.94f,.91f); r.offsetMin=Vector2.zero; r.offsetMax=Vector2.zero;
        Image sky=pv.GetComponent<Image>(); sky.color=new Color(.20f,.40f,.49f,1);
        GameObject ground=MakePanel(pv.transform,"Ground Preview",new Color(.10f,.20f,.16f,1)); RectTransform gr=ground.GetComponent<RectTransform>(); gr.anchorMin=new Vector2(0,0); gr.anchorMax=new Vector2(1,.45f); gr.offsetMin=Vector2.zero; gr.offsetMax=Vector2.zero;
        GameObject hp=MakePanel(pv.transform,"HP Preview",new Color(.78f,.25f,.27f,1)); RectTransform hr=hp.GetComponent<RectTransform>(); hr.anchorMin=new Vector2(.05f,.90f); hr.anchorMax=new Vector2(.55f,.94f); hr.offsetMin=Vector2.zero; hr.offsetMax=Vector2.zero;
        crosshairText=MakeText(pv.transform,"+",23,TextAnchor.MiddleCenter,Color.white,Vector2.zero,new Vector2(38,38),new Vector2(.5f,.5f),new Vector2(.5f,.5f));
        previewInfo=MakeText(parent,"FOV 90°  •  1920x1080  •  High",13,TextAnchor.UpperLeft,Dim,new Vector2(12,-20),new Vector2(260,120),new Vector2(0,0.39f),new Vector2(1,.57f));
        MakeText(parent,"Preview reflects brightness, contrast, crosshair and HUD choices. Unsupported renderer options are visibly marked.",12,TextAnchor.UpperLeft,Dim,new Vector2(12,12),new Vector2(260,110),new Vector2(0,0),new Vector2(1,.22f));
    }

    private void BuildDisplayModal(Transform parent)
    {
        modalRoot=MakePanel(parent,"Display Confirm Modal",new Color(0,0,0,.86f)); Stretch(modalRoot.GetComponent<RectTransform>());
        GameObject box=MakePanel(modalRoot.transform,"Display Confirm Box",Panel); RectTransform br=box.GetComponent<RectTransform>(); br.anchorMin=br.anchorMax=new Vector2(.5f,.5f); br.pivot=new Vector2(.5f,.5f); br.sizeDelta=new Vector2(430,210);
        MakeText(box.transform,"Keep these display settings?",20,TextAnchor.MiddleCenter,TextColor,new Vector2(0,-15),new Vector2(390,40),new Vector2(.5f,1),new Vector2(.5f,1));
        countdownText=MakeText(box.transform,"Reverting in 15 seconds if you do nothing.",14,TextAnchor.MiddleCenter,Dim,new Vector2(0,-67),new Vector2(390,35),new Vector2(.5f,1),new Vector2(.5f,1));
        MakeButton(box.transform,"Keep changes",KeepDisplayChanges,new Vector2(150,38)).GetComponent<RectTransform>().anchoredPosition=new Vector2(-90,-147);
        MakeButton(box.transform,"Revert",RevertDisplayChanges,new Vector2(120,38)).GetComponent<RectTransform>().anchoredPosition=new Vector2(90,-147);
        modalRoot.SetActive(false);
    }

    private void BuildImportModal(Transform parent)
    {
        importModal=MakePanel(parent,"Import Settings Modal",new Color(0,0,0,.84f)); Stretch(importModal.GetComponent<RectTransform>());
        GameObject box=MakePanel(importModal.transform,"Import Box",Panel); RectTransform br=box.GetComponent<RectTransform>(); br.anchorMin=br.anchorMax=new Vector2(.5f,.5f); br.pivot=new Vector2(.5f,.5f); br.sizeDelta=new Vector2(620,330);
        MakeText(box.transform,"IMPORT SETTINGS JSON",19,TextAnchor.MiddleLeft,Gold,new Vector2(18,-12),new Vector2(500,36),new Vector2(0,1),new Vector2(0,1));
        GameObject field=MakePanel(box.transform,"Import Field",new Color(.02f,.04f,.05f,1)); RectTransform fr=field.GetComponent<RectTransform>(); fr.anchorMin=new Vector2(.04f,.23f); fr.anchorMax=new Vector2(.96f,.83f); fr.offsetMin=Vector2.zero; fr.offsetMax=Vector2.zero;
        importField=field.AddComponent<InputField>(); importField.targetGraphic=field.GetComponent<Image>(); Text placeholder=MakeText(field.transform,"Paste exported JSON here",13,TextAnchor.UpperLeft,Dim,new Vector2(8,-6),new Vector2(-16,-12),Vector2.zero,Vector2.one); importField.placeholder=placeholder;
        Text inputText=MakeText(field.transform,"",13,TextAnchor.UpperLeft,TextColor,new Vector2(8,-6),new Vector2(-16,-12),Vector2.zero,Vector2.one); importField.textComponent=inputText; importField.lineType=InputField.LineType.MultiLineNewline;
        MakeButton(box.transform,"Import",ImportSettings,new Vector2(120,38)).GetComponent<RectTransform>().anchoredPosition=new Vector2(170,24);
        MakeButton(box.transform,"Cancel",()=>importModal.SetActive(false),new Vector2(120,38)).GetComponent<RectTransform>().anchoredPosition=new Vector2(30,24);
        importModal.SetActive(false);
    }

    private void BuildHudOptions()
    {
        GameObject hud = new GameObject("Last Pawn Overlay HUD",typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
        DontDestroyOnLoad(hud);
        Canvas hudCanvas=hud.GetComponent<Canvas>(); hudCanvas.renderMode=RenderMode.ScreenSpaceOverlay; hudCanvas.sortingOrder=25;
        CanvasScaler scaler=hud.GetComponent<CanvasScaler>(); scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution=new Vector2(1920,1080);
        fpsText=MakeText(hud.transform,"",14,TextAnchor.UpperRight,new Color(.6f,1f,.65f),new Vector2(-18,-16),new Vector2(140,28),new Vector2(1,1),new Vector2(1,1));
        fpsText.gameObject.SetActive(false);
        hudCrosshairText=MakeText(hud.transform,"+",22,TextAnchor.MiddleCenter,Color.white,Vector2.zero,new Vector2(38,38),new Vector2(.5f,.5f),new Vector2(.5f,.5f));
    }

    private void ShowTab(string tab)
    {
        activeTab=tab;
        foreach(KeyValuePair<string,Button> entry in tabButtons)
        {
            bool selected=entry.Key==activeTab;
            Image image=entry.Value!=null?entry.Value.GetComponent<Image>():null;
            if(image!=null)image.color=selected?new Color(.25f,.19f,.10f,1f):new Color(.04f,.09f,.12f,1f);
            if(entry.Value!=null){ColorBlock cb=entry.Value.colors;cb.normalColor=selected?new Color(.25f,.19f,.10f,1f):new Color(.04f,.09f,.12f,1f);entry.Value.colors=cb;}
        }
        if(mainContent==null || !tabs.ContainsKey(tab)) return;
        for(int i=mainContent.transform.childCount-1;i>=0;i--) Destroy(mainContent.transform.GetChild(i).gameObject);
        List<Definition> rows=tabs[tab];
        for(int i=0;i<rows.Count;i++) CreateRow(rows[i]);
        UpdateStatus(); UpdatePreview();
    }

    private void CreateRow(Definition d)
    {
        if(d.kind==Kind.Section)
        {
            Text section=MakeText(mainContent.transform,d.label.ToUpperInvariant(),14,TextAnchor.MiddleLeft,Gold,new Vector2(0,0),new Vector2(0,27),Vector2.zero,Vector2.one);
            LayoutElement le=section.gameObject.AddComponent<LayoutElement>(); le.minHeight=27; le.preferredHeight=27; return;
        }
        GameObject row=MakePanel(mainContent.transform,"Setting Row - "+d.label,Row);
        LayoutElement rowLE=row.AddComponent<LayoutElement>(); rowLE.minHeight=62; rowLE.preferredHeight=62;
        Text label=MakeText(row.transform,d.label,15,TextAnchor.MiddleLeft,d.supported?TextColor:Dim,new Vector2(12,3),new Vector2(0,31),new Vector2(0,0),new Vector2(.56f,1));
        Text hint=MakeText(row.transform,d.supported?d.hint:"Not available in this game build",11,TextAnchor.MiddleLeft,Dim,new Vector2(12,-18),new Vector2(0,24),new Vector2(0,0),new Vector2(.56f,1));
        if(d.kind==Kind.Info || !d.supported) return;
        string value=GetWorking(d.key,d.defaultValue);
        if(d.kind==Kind.Slider)
        {
            Slider slider=CreateSlider(row.transform,ParseFloat(value,d.min),d.min,d.max,v=>SetWorking(d.key,v.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)));
            RectTransform sr=slider.GetComponent<RectTransform>(); sr.anchorMin=new Vector2(.60f,.25f); sr.anchorMax=new Vector2(.90f,.75f); sr.offsetMin=Vector2.zero; sr.offsetMax=Vector2.zero;
            Text val=MakeText(row.transform,value+ (d.key=="fov"?"°":d.key=="xsize"?" px":""),13,TextAnchor.MiddleRight,Gold,new Vector2(-8,0),new Vector2(70,34),new Vector2(.9f,.2f),new Vector2(1,.8f));
            slider.onValueChanged.AddListener(v=>val.text=Mathf.RoundToInt(v).ToString()+(d.key=="fov"?"°":d.key=="xsize"?" px":""));
        }
        else if(d.kind==Kind.Toggle)
        {
            Toggle toggle=CreateToggle(row.transform,value=="true",v=>SetWorking(d.key,v?"true":"false"));
            RectTransform tr=toggle.GetComponent<RectTransform>(); tr.anchorMin=new Vector2(.84f,.18f); tr.anchorMax=new Vector2(.96f,.82f); tr.offsetMin=Vector2.zero; tr.offsetMax=Vector2.zero;
        }
        else if(d.kind==Kind.Choice)
        {
            Button b=MakeButton(row.transform,"",()=>CycleChoice(d),new Vector2(185,38));
            RectTransform r=b.GetComponent<RectTransform>(); r.anchorMin=new Vector2(.60f,.18f); r.anchorMax=new Vector2(.97f,.82f); r.offsetMin=Vector2.zero; r.offsetMax=Vector2.zero;
            Text t=b.GetComponentInChildren<Text>(); t.text=value;
        }
        else if(d.kind==Kind.Key)
        {
            string[] info=d.defaultValue.Split('|');
            Button b=MakeButton(row.transform,GetKeyDisplay(info[0],info.Length>1?info[1]:""),()=>BeginBinding(d),new Vector2(185,38));
            RectTransform r=b.GetComponent<RectTransform>(); r.anchorMin=new Vector2(.60f,.18f); r.anchorMax=new Vector2(.97f,.82f); r.offsetMin=Vector2.zero; r.offsetMax=Vector2.zero;
        }
    }

    private void CycleChoice(Definition d)
    {
        string current=GetWorking(d.key,d.defaultValue); int index=Array.IndexOf(d.options,current); index=(index+1)%d.options.Length; SetWorking(d.key,d.options[index]); ShowTab(activeTab);
    }

    private void SetWorking(string key,string value)
    {
        working[key]=value; UpdateStatus(); UpdatePreview();
    }

    private string GetWorking(string key,string fallback)
    { string value; return working.TryGetValue(key,out value)?value:fallback; }

    private void UpdateStatus()
    {
        bool dirty=false;
        foreach(KeyValuePair<string,string> pair in working)
        { string old; if(!saved.TryGetValue(pair.Key,out old)||old!=pair.Value){dirty=true;break;} }
        if(statusText!=null) statusText.text=dirty?"Unsaved changes":"All changes saved";
    }

    private void UpdatePreview()
    {
        if(previewInfo==null) return;
        previewInfo.text="FOV "+GetWorking("fov","90")+"°  •  "+GetWorking("res","1920x1080")+"  •  "+GetWorking("win","Borderless")+"  •  "+GetWorking("fps","60")+" FPS cap  •  "+GetWorking("preset","High");
        if(crosshairText!=null)
        {
            string style=GetWorking("xstyle","Cross");
            crosshairText.text=style=="Dot"?"•":style=="Circle"?"○":style=="Chevron"?"⌃":"+";
            crosshairText.fontSize=Mathf.Clamp(ParseInt(GetWorking("xsize","16"),16),8,40);
            string c=GetWorking("xcol","White");
            crosshairText.color=c=="Green"?Color.green:c=="Cyan"?Color.cyan:c=="Red"?Color.red:c=="Yellow"?Color.yellow:Color.white;
        }
    }

    private void BeginBinding(Definition d)
    {
        string[] info=d.defaultValue.Split('|'); string actionName=info[0]; string part=info.Length>1?info[1]:"";
        SetStatus("PRESS A NEW KEY OR ESC TO CANCEL");
        if(actionName=="" || actionName=="null") return;
        if(actionName=="Move" || actionName=="Jump" || actionName=="Sprint")
        {
            FindPlayerInput();
            InputAction action=playerInput!=null&&playerInput.actions!=null?playerInput.actions.FindAction(actionName,false):null;
            if(action==null){SetStatus("PLAYER INPUT NOT FOUND");return;}
            int bindingIndex=actionName=="Move"?FindCompositePart(action,part):0;
            if(bindingIndex<0){SetStatus("BINDING NOT FOUND");return;}
            action.Disable();
            action.PerformInteractiveRebinding(bindingIndex).WithExpectedControlType("Button").WithControlsHavingToMatchPath("<Keyboard>").WithCancelingThrough("<Keyboard>/escape")
                .OnComplete(op=>{op.Dispose();action.Enable();SaveActionOverrides();ShowTab(activeTab);SetStatus("BINDING SAVED");})
                .OnCancel(op=>{op.Dispose();action.Enable();ShowTab(activeTab);SetStatus("BINDING CANCELLED");}).Start();
        }
        else
        {
            LastPawnInputBindings.BeginRebind(actionName,display=>{ShowTab(activeTab);SetStatus(actionName.ToUpperInvariant()+" BINDING SAVED");},()=>{ShowTab(activeTab);SetStatus("BINDING CANCELLED");});
        }
    }

    private int FindCompositePart(InputAction action,string part)
    {
        for(int i=0;i<action.bindings.Count;i++)
            if(action.bindings[i].isPartOfComposite&&string.Equals(action.bindings[i].name,part,StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    private string GetKeyDisplay(string actionName,string part)
    {
        if(actionName=="Move"||actionName=="Jump"||actionName=="Sprint")
        {
            FindPlayerInput();
            InputAction action=playerInput!=null&&playerInput.actions!=null?playerInput.actions.FindAction(actionName,false):null;
            if(action==null) return "Unavailable";
            int i=actionName=="Move"?FindCompositePart(action,part):0;
            return i>=0? action.GetBindingDisplayString(i):"—";
        }
        return LastPawnInputBindings.GetDisplayName(actionName);
    }

    private void FindPlayerInput()
    {
        playerInput=FindFirstObjectByType<PlayerInput>();
        if(playerInput==null||playerInput==overridesLoadedFor||playerInput.actions==null) return;
        string json=PlayerPrefs.GetString(Pref+"ActionOverrides",string.Empty);
        if(!string.IsNullOrEmpty(json))
        {
            try{playerInput.actions.LoadBindingOverridesFromJson(json);}catch(Exception ex){Debug.LogWarning("Could not load saved action bindings: "+ex.Message);}
        }
        overridesLoadedFor=playerInput;
    }

    private void SaveActionOverrides()
    {
        FindPlayerInput();
        if(playerInput!=null&&playerInput.actions!=null){PlayerPrefs.SetString(Pref+"ActionOverrides",playerInput.actions.SaveBindingOverridesAsJson());PlayerPrefs.Save();}
    }

    private Slider CreateSlider(Transform parent,float value,float min,float max,Action<float> changed)
    {
        GameObject go=new GameObject("Slider",typeof(RectTransform),typeof(Slider));go.transform.SetParent(parent,false);
        GameObject track=MakePanel(go.transform,"Track",new Color(.035f,.07f,.085f,1));RectTransform tr=track.GetComponent<RectTransform>();tr.anchorMin=new Vector2(0,.36f);tr.anchorMax=new Vector2(1,.64f);tr.offsetMin=Vector2.zero;tr.offsetMax=Vector2.zero;
        GameObject fill=MakePanel(track.transform,"Fill",Gold);RectTransform fr=fill.GetComponent<RectTransform>();fr.anchorMin=Vector2.zero;fr.anchorMax=Vector2.one;fr.offsetMin=Vector2.zero;fr.offsetMax=Vector2.zero;
        GameObject handle=MakePanel(go.transform,"Handle",TextColor);RectTransform hr=handle.GetComponent<RectTransform>();hr.sizeDelta=new Vector2(16,24);
        Slider slider=go.GetComponent<Slider>();slider.minValue=min;slider.maxValue=max;slider.fillRect=fr;slider.handleRect=hr;slider.targetGraphic=handle.GetComponent<Image>();slider.value=value;slider.onValueChanged.AddListener(v=>changed?.Invoke(v));return slider;
    }

    private Toggle CreateToggle(Transform parent,bool value,Action<bool> changed)
    {
        GameObject go=new GameObject("Switch",typeof(RectTransform),typeof(Image),typeof(Toggle));go.transform.SetParent(parent,false);
        Image bg=go.GetComponent<Image>();bg.color=new Color(.03f,.07f,.09f,1);GameObject mark=MakePanel(go.transform,"Switch Mark",Gold);RectTransform mr=mark.GetComponent<RectTransform>();mr.anchorMin=new Vector2(.06f,.12f);mr.anchorMax=new Vector2(.48f,.88f);mr.offsetMin=Vector2.zero;mr.offsetMax=Vector2.zero;
        Toggle toggle=go.GetComponent<Toggle>();toggle.targetGraphic=bg;toggle.graphic=mark.GetComponent<Image>();toggle.isOn=value;toggle.onValueChanged.AddListener(v=>{mr.anchorMin=v?new Vector2(.52f,.12f):new Vector2(.06f,.12f);mr.anchorMax=v?new Vector2(.94f,.88f):new Vector2(.48f,.88f);changed(v);});return toggle;
    }

    private void ResetTab()
    {
        List<Definition> list=tabs[activeTab];for(int i=0;i<list.Count;i++)if(!string.IsNullOrEmpty(list[i].key))working[list[i].key]=defaults[list[i].key];
        if(activeTab=="Controls") ResetBindingsInMemory();
        ShowTab(activeTab);UpdateStatus();
    }

    private void ResetAll()
    {
        foreach(KeyValuePair<string,string> pair in defaults)working[pair.Key]=pair.Value;
        ResetBindingsInMemory();
        ShowTab(activeTab);UpdateStatus();
    }


    private void ResetBindingsInMemory()
    {
        LastPawnInputBindings.ResetCustomDefaults();
        FindPlayerInput();
        if(playerInput!=null&&playerInput.actions!=null)
        {
            playerInput.actions.RemoveAllBindingOverrides();
            overridesLoadedFor=playerInput;
        }
        PlayerPrefs.DeleteKey(Pref+"ActionOverrides");
    }

    private void RevertChanges()
    {
        foreach(KeyValuePair<string,string> pair in saved)working[pair.Key]=pair.Value;
        ApplySettings();ShowTab(activeTab);SetStatus("UNSAVED CHANGES DISCARDED");
    }

    private void ApplyChanges()
    {
        bool displayChanged=GetWorking("res","1920x1080")!=GetSaved("res")||GetWorking("win","Borderless")!=GetSaved("win");
        Dictionary<string,string> old=new Dictionary<string,string>(saved);
        ApplySettings();
        if(displayChanged)
        {
            displayRevertSnapshot=old;
            if(modalRoot!=null)modalRoot.SetActive(true);
            if(countdownRoutine!=null)StopCoroutine(countdownRoutine);
            countdownRoutine=StartCoroutine(DisplayCountdown());
        }
        else CommitWorking();
    }

    private IEnumerator DisplayCountdown()
    {
        int seconds=15;
        while(seconds>0)
        {
            if(countdownText!=null)countdownText.text="Reverting in "+seconds+" seconds if you do nothing.";
            yield return new WaitForSecondsRealtime(1f);seconds--;
        }
        RevertDisplayChanges();
    }

    private void KeepDisplayChanges()
    {
        if(countdownRoutine!=null)StopCoroutine(countdownRoutine);countdownRoutine=null;
        if(modalRoot!=null)modalRoot.SetActive(false);CommitWorking();
    }

    private void RevertDisplayChanges()
    {
        if(countdownRoutine!=null)StopCoroutine(countdownRoutine);countdownRoutine=null;
        if(modalRoot!=null)modalRoot.SetActive(false);
        if(displayRevertSnapshot!=null)
        {
            foreach(KeyValuePair<string,string> pair in displayRevertSnapshot)working[pair.Key]=pair.Value;
            ApplySettings();displayRevertSnapshot=null;ShowTab(activeTab);SetStatus("DISPLAY SETTINGS REVERTED");
        }
    }

    private void CommitWorking()
    {
        foreach(KeyValuePair<string,string> pair in working)
        { saved[pair.Key]=pair.Value;PlayerPrefs.SetString(Pref+pair.Key,pair.Value); }
        PlayerPrefs.Save();SaveActionOverrides();UpdateStatus();SetStatus("SETTINGS APPLIED");
    }

    private string GetSaved(string key)
    {string v;return saved.TryGetValue(key,out v)?v:"";}

    private void ExportSettings()
    {
        System.Text.StringBuilder json = new System.Text.StringBuilder();
        json.Append("{\n");
        bool first = true;
        foreach (KeyValuePair<string, string> pair in working)
        {
            Definition def = definitions.Find(d => d.key == pair.Key);
            if (def == null || def.kind == Kind.Key) continue;
            bool boolean = def.defaultValue == "true" || def.defaultValue == "false";
            bool numeric = def.kind == Kind.Slider;
            AppendJsonEntry(json, pair.Key, pair.Value, boolean || numeric, ref first);
        }

        string[] actionNames = { "Attack", "Dodge", "Dash", "Interact", "Inventory", "Map", "Pause" };
        for (int i = 0; i < actionNames.Length; i++)
            AppendJsonEntry(json, "binding_" + actionNames[i], LastPawnInputBindings.GetBindingPath(actionNames[i]), false, ref first);

        FindPlayerInput();
        if (playerInput != null && playerInput.actions != null)
            AppendJsonEntry(json, "binding_PlayerInputOverrides", playerInput.actions.SaveBindingOverridesAsJson(), false, ref first);

        json.Append("\n}");
        GUIUtility.systemCopyBuffer = json.ToString();
        SetStatus("SETTINGS AND KEYBINDINGS JSON COPIED TO CLIPBOARD");
    }

    private static void AppendJsonEntry(System.Text.StringBuilder json, string key, string value, bool raw, ref bool first)
    {
        if (!first) json.Append(",\n");
        first = false;
        json.Append("  \"").Append(key).Append("\": ");
        if (raw) json.Append(string.IsNullOrEmpty(value) ? "0" : value);
        else json.Append("\"").Append((value ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"")).Append("\"");
    }

    private void OpenImport()
    {
        if(importField!=null)importField.text="";if(importModal!=null)importModal.SetActive(true);
        if(importField!=null){EventSystem.current?.SetSelectedGameObject(importField.gameObject);importField.ActivateInputField();}
    }

    private void ImportSettings()
    {
        if (importField == null) return;
        try
        {
            string json = importField.text;
            System.Text.RegularExpressions.MatchCollection matches = System.Text.RegularExpressions.Regex.Matches(
                json,
                "\"(?<key>[^\"]+)\"\\s*:\\s*(?:\"(?<str>(?:\\\\.|[^\"])*?)\"|(?<raw>true|false|-?\\d+(?:\\.\\d+)?))",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (matches.Count == 0) throw new Exception("No setting pairs found");

            int imported = 0;
            for (int i = 0; i < matches.Count; i++)
            {
                string key = matches[i].Groups["key"].Value;
                string value = matches[i].Groups["str"].Success ? matches[i].Groups["str"].Value : matches[i].Groups["raw"].Value;
                value = value.Replace("\\\"", "\"").Replace("\\\\", "\\");

                if (key.StartsWith("binding_", StringComparison.Ordinal))
                {
                    string bindingName = key.Substring("binding_".Length);
                    if (bindingName == "PlayerInputOverrides")
                    {
                        FindPlayerInput();
                        if (playerInput != null && playerInput.actions != null)
                        {
                            playerInput.actions.RemoveAllBindingOverrides();
                            if (!string.IsNullOrEmpty(value)) playerInput.actions.LoadBindingOverridesFromJson(value);
                            overridesLoadedFor = playerInput;
                            SaveActionOverrides();
                            imported++;
                        }
                    }
                    else if (LastPawnInputBindings.SetBindingPath(bindingName, value)) imported++;
                    continue;
                }

                if (!defaults.ContainsKey(key)) continue;
                Definition def = definitions.Find(d => d.key == key);
                if (def == null || def.kind == Kind.Key) continue;
                if (def.kind == Kind.Slider)
                {
                    float number;
                    if (!float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out number)) continue;
                    value = Mathf.Clamp(number, def.min, def.max).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                }
                else if (def.kind == Kind.Toggle)
                {
                    if (value != "true" && value != "false") continue;
                }
                else if (def.kind == Kind.Choice)
                {
                    if (Array.IndexOf(def.options, value) < 0) continue;
                }
                working[key] = value;
                imported++;
            }
            importModal.SetActive(false);
            ShowTab(activeTab);
            SetStatus(imported + " SETTINGS / BINDINGS IMPORTED - PRESS APPLY TO SAVE");
        }
        catch (Exception ex)
        {
            SetStatus("IMPORT FAILED: " + ex.Message);
        }
    }

    private void ApplySettings()
    {
        // Audio
        float master=GetFloat("v_master",80)/100f;
        AudioListener.volume=master;
        LastPawnAudioDirector.SfxVolume=GetFloat("v_sfx",80)/100f;
        LastPawnAudioDirector.MusicVolume=GetFloat("v_music",60)/100f;
        LastPawnAudioDirector.CameraShakeMultiplier=GetFloat("shake",50)/50f;
        ApplyAdditionalAudioCategories();

        // Display and frame pacing
        string resolution=GetWorking("res","1920x1080");int width=1920,height=1080;
        string[] parts=resolution.Split('x');if(parts.Length==2){int.TryParse(parts[0],out width);int.TryParse(parts[1],out height);}
        if(width>0&&height>0)Screen.SetResolution(width,height,ParseWindowMode(GetWorking("win","Borderless")));
        QualitySettings.vSyncCount=GetBool("vsync",true)?1:0;
        string cap=GetWorking("fps","60");Application.targetFrameRate=cap=="Unlimited"?-1:ParseInt(cap,60);
        UniversalRenderPipelineAsset urp=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if(urp!=null)urp.renderScale=GetFloat("scale",100)/100f;
        Screen.fullScreenMode=ParseWindowMode(GetWorking("win","Borderless"));
        if(Display.displays.Length>1&&GetWorking("mon","Monitor 1")=="Monitor 2")Display.displays[1].Activate();

        // Quality
        ApplyQualityPreset(GetWorking("preset","High"));
        string sh=GetWorking("shadows","High");QualitySettings.shadows=sh=="Off"?UnityEngine.ShadowQuality.Disable:sh=="Low"?UnityEngine.ShadowQuality.HardOnly:UnityEngine.ShadowQuality.All;
        string tex=GetWorking("textures","High");QualitySettings.globalTextureMipmapLimit=tex=="Low"?2:tex=="Medium"?1:0;
        string aa=GetWorking("aa","Off");
        int msaa=aa=="MSAA 2x"?2:aa=="MSAA 4x"?4:0;
        QualitySettings.antiAliasing=msaa;
        if(urp!=null)
        {
            System.Reflection.PropertyInfo msaaProperty=urp.GetType().GetProperty("msaaSampleCount");
            if(msaaProperty!=null&&msaaProperty.CanWrite)msaaProperty.SetValue(urp,msaa,null);
        }
        QualitySettings.lodBias=Mathf.Lerp(.5f,4f,GetFloat("viewdist",80)/100f);
        RenderSettings.reflectionIntensity=GetWorking("reflections","High")=="Off"?0f:GetWorking("reflections","High")=="Low"?.25f:GetWorking("reflections","High")=="Ultra"?1f:.7f;
        ApplyParticleQuality(GetWorking("particles","High"));

        // Camera and post processing
        float fov=GetFloat("fov",90f);Camera cam=Camera.main;if(cam!=null)cam.fieldOfView=fov;
        CinemachineCamera[] virtualCameras=FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None);
        for(int i=0;i<virtualCameras.Length;i++){LensSettings lens=virtualCameras[i].Lens;lens.FieldOfView=fov;virtualCameras[i].Lens=lens;}
        LastPawnCameraSettings.SensitivityX=Mathf.Clamp(GetFloat("sensx",40)/40f,.1f,3f);
        LastPawnCameraSettings.SensitivityY=Mathf.Clamp(GetFloat("sensy",40)/40f,.1f,3f);
        LastPawnCameraSettings.InvertY=GetBool("invy",false);LastPawnCameraSettings.Save();
        LastPawnCameraSettings.SprintToggle=GetWorking("sprintm","Hold")=="Toggle";
        DifficultyDamageMultiplier=GetWorking("diff","Normal")=="Story"?.5f:GetWorking("diff","Normal")=="Easy"?.75f:GetWorking("diff","Normal")=="Hard"?1.25f:GetWorking("diff","Normal")=="Nightmare"?1.6f:1f;

        if(colorAdjustments!=null){colorAdjustments.active=true;colorAdjustments.postExposure.Override(Mathf.Lerp(-1f,1f,(GetFloat("bright",100)-50f)/100f));colorAdjustments.contrast.Override(GetFloat("contrast",100)-100f);}
        if(filmGrain!=null){filmGrain.active=GetBool("grain",false);filmGrain.intensity.Override(filmGrain.active?.22f:0f);}
        if(chromaticAberration!=null){chromaticAberration.active=GetBool("chroma",false);chromaticAberration.intensity.Override(chromaticAberration.active?.18f:0f);}
        if(depthOfField!=null){depthOfField.active=GetBool("dof",false);depthOfField.mode.Override(DepthOfFieldMode.Gaussian);depthOfField.gaussianStart.Override(10f);depthOfField.gaussianEnd.Override(35f);depthOfField.gaussianMaxRadius.Override(.5f);}
        ApplyHeadBob();ApplyInterfaceSettings();ApplyCrosshair();
    }

    private void ApplyQualityPreset(string preset)
    {
        string wanted=preset.ToLowerInvariant();if(wanted=="custom")return;
        string[] names=QualitySettings.names;if(names==null||names.Length==0)return;
        for(int i=0;i<names.Length;i++)if(names[i].ToLowerInvariant().Contains(wanted)){QualitySettings.SetQualityLevel(i,true);return;}
        QualitySettings.SetQualityLevel(Mathf.Clamp(preset=="Low"?0:preset=="Medium"?1:Mathf.Max(0,names.Length-1),0,names.Length-1),true);
    }

    private void ApplyParticleQuality(string quality)
    {
        ParticleSystem[] systems=FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include,FindObjectsSortMode.None);
        float factor=quality=="Low"?.35f:quality=="Medium"?.65f:quality=="Ultra"?1.35f:1f;
        for(int i=0;i<systems.Length;i++)
        {
            ParticleSystem ps=systems[i];if(ps==null)continue;
            if(!particleDefaults.ContainsKey(ps))particleDefaults[ps]=ps.main.maxParticles;
            var main=ps.main;main.maxParticles=Mathf.Clamp(Mathf.RoundToInt(particleDefaults[ps]*factor),8,10000);
        }
    }

    private void ApplyHeadBob()
    {
        CameraHeadBob[] bobs=FindObjectsByType<CameraHeadBob>(FindObjectsInactive.Include,FindObjectsSortMode.None);
        float factor=GetFloat("bob",50)/50f;
        for(int i=0;i<bobs.Length;i++)
        {
            CameraHeadBob b=bobs[i];if(b==null)continue;
            b.walkBobAmount=.025f*factor;b.runBobAmount=.055f*factor;
            b.enabled=factor>0.001f;
        }
    }

    private void ApplyAdditionalAudioCategories()
    {
        float voice=GetFloat("v_voice",90)/100f,ambient=GetFloat("v_amb",70)/100f,ui=GetFloat("v_ui",50)/100f;
        AudioSource[] sources=FindObjectsByType<AudioSource>(FindObjectsInactive.Include,FindObjectsSortMode.None);
        for(int i=0;i<sources.Length;i++)
        {
            AudioSource source=sources[i];if(source==null)continue;
            string n=(source.gameObject.name+" "+source.clip?.name).ToLowerInvariant();
            // Music is controlled by LastPawnAudioDirector; skip it here to avoid double scaling.
            if(n.Contains("music")) continue;
            if(!audioDefaults.ContainsKey(source))audioDefaults[source]=source.volume;
            float scale=n.Contains("voice")||n.Contains("dialog")?voice:n.Contains("ambient")||n.Contains("ambience")?ambient:n.Contains("ui")?ui:1f;
            source.volume=audioDefaults[source]*scale;
        }
    }

    private void ApplyInterfaceSettings()
    {
        PlayerHealth health=FindFirstObjectByType<PlayerHealth>();
        if(health!=null&&health.healthBarUI!=null)health.healthBarUI.gameObject.SetActive(GetBool("h_health",true));
        float scale=GetFloat("uiscale",100)/100f*GetFloat("hudscale",100)/100f;
        Canvas[] canvases=FindObjectsByType<Canvas>(FindObjectsInactive.Include,FindObjectsSortMode.None);
        for(int i=0;i<canvases.Length;i++)
        {
            Canvas c=canvases[i];if(c==null||c==canvas)continue;
            string canvasName=c.gameObject.name;
            // Keep the map and all existing exploration/combat key prompts untouched.
            if(canvasName.IndexOf("Settings",StringComparison.OrdinalIgnoreCase)>=0 ||
               canvasName.IndexOf("Map",StringComparison.OrdinalIgnoreCase)>=0 ||
               canvasName.IndexOf("Prompt",StringComparison.OrdinalIgnoreCase)>=0 ||
               canvasName.IndexOf("Dodge",StringComparison.OrdinalIgnoreCase)>=0 ||
               canvasName.IndexOf("Hint",StringComparison.OrdinalIgnoreCase)>=0) continue;
            CanvasScaler cs=c.GetComponent<CanvasScaler>();
            if(cs!=null)
            {
                if(!scalerDefaults.ContainsKey(cs))scalerDefaults[cs]=cs.referenceResolution;
                Vector2 reference=scalerDefaults[cs];
                cs.referenceResolution=new Vector2(reference.x/Mathf.Clamp(scale,.5f,1.5f),reference.y/Mathf.Clamp(scale,.5f,1.5f));
            }
            CanvasGroup cg=c.GetComponent<CanvasGroup>();if(cg==null)cg=c.gameObject.AddComponent<CanvasGroup>();
            cg.alpha=GetFloat("hudop",100)/100f;
        }
    }

    private void ApplyCrosshair()
    {
        string style=GetWorking("xstyle","Cross");
        string glyph=style=="Dot"?"•":style=="Circle"?"○":style=="Chevron"?"⌃":"+";
        int size=ParseInt(GetWorking("xsize","16"),16);
        string col=GetWorking("xcol","White");Color color=col=="Green"?Color.green:col=="Cyan"?Color.cyan:col=="Red"?Color.red:col=="Yellow"?Color.yellow:Color.white;
        if(crosshairText!=null){crosshairText.text=glyph;crosshairText.fontSize=size;crosshairText.color=color;}
        if(hudCrosshairText!=null){hudCrosshairText.text=glyph;hudCrosshairText.fontSize=size;hudCrosshairText.color=color;hudCrosshairText.enabled=true;}
    }

    private void UpdateFpsCounter()
    {
        if(fpsText==null)return;
        bool show=GetBool("h_fps",false);if(fpsText.gameObject.activeSelf!=show)fpsText.gameObject.SetActive(show);
        if(!show)return;
        fpsAccum+=Time.unscaledDeltaTime;fpsFrames++;
        if(Time.unscaledTime>=fpsUpdateAt+.5f)
        {float fps=fpsAccum>0?fpsFrames/fpsAccum:0;fpsText.text=Mathf.RoundToInt(fps)+" FPS";fpsAccum=0;fpsFrames=0;fpsUpdateAt=Time.unscaledTime;}
    }

    private void Pause()
    {
        if(paused)return;
        LastPawnInventoryUI inventory=LastPawnInventoryUI.Instance;if(inventory!=null)inventory.CloseFromExternal();
        paused=true;previousTimeScale=Time.timeScale;previousAudioPause=AudioListener.pause;previousCursorVisible=Cursor.visible;previousCursorLock=Cursor.lockState;
        Time.timeScale=0f;AudioListener.pause=true;root.SetActive(true);menuGroup.alpha=1f;menuGroup.interactable=true;menuGroup.blocksRaycasts=true;
        LastPawnCameraSettings.UIRequiresUnlockedCursor=true;Cursor.visible=true;Cursor.lockState=CursorLockMode.None;FindPlayerInput();PausePlayerBehaviours();ShowTab(activeTab);
    }

    private void Resume()
    {
        if(!paused)return;
        if(countdownRoutine!=null)RevertDisplayChanges();
        paused=false;Time.timeScale=previousTimeScale<=0f?1f:previousTimeScale;AudioListener.pause=backgroundPausedAudio?true:previousAudioPause;
        RestorePausedBehaviours();menuGroup.interactable=false;menuGroup.blocksRaycasts=false;root.SetActive(false);
        LastPawnCameraSettings.UIRequiresUnlockedCursor=false;Cursor.visible=previousCursorVisible;Cursor.lockState=previousCursorLock;
    }

    private void PausePlayerBehaviours()
    {
        StarterAssetsInputs inputs=FindFirstObjectByType<StarterAssetsInputs>();if(inputs!=null){inputs.move=Vector2.zero;inputs.look=Vector2.zero;inputs.jump=false;inputs.sprint=false;}
        pausedBehaviours.Clear();priorEnabled.Clear();
        Type[] types={typeof(FirstPersonController),typeof(PlayerInput),typeof(PlayerSword),typeof(PlayerDodge),typeof(PlayerInteractionPrompt),typeof(InteractiveDungeonMap),typeof(PlayerStaminaDash),typeof(PlayerDefeatFallSequence),typeof(RookBossController),typeof(RookAdvancedBossMoves),typeof(RookSwordCombat),typeof(RookTendrils),typeof(CameraHeadBob),typeof(CameraShake),typeof(BossHealthBarDefeatFade),typeof(RookFirstAttackDodgeHint)};
        MonoBehaviour[] all=FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include,FindObjectsSortMode.None);HashSet<Behaviour> seen=new HashSet<Behaviour>();
        for(int i=0;i<all.Length;i++)
        {
            Behaviour b=all[i];if(b==null||!b.gameObject.scene.IsValid()||!b.gameObject.scene.isLoaded)continue;
            bool match=false;for(int j=0;j<types.Length;j++)if(types[j].IsInstanceOfType(b)){match=true;break;}
            if(!match||!seen.Add(b))continue;pausedBehaviours.Add(b);priorEnabled.Add(b.enabled);b.enabled=false;
        }
    }

    private void RestorePausedBehaviours()
    {
        for(int i=0;i<pausedBehaviours.Count;i++)if(pausedBehaviours[i]!=null)pausedBehaviours[i].enabled=priorEnabled[i];
        pausedBehaviours.Clear();priorEnabled.Clear();
        StarterAssetsInputs inputs=FindFirstObjectByType<StarterAssetsInputs>();if(inputs!=null){inputs.move=Vector2.zero;inputs.look=Vector2.zero;inputs.jump=false;inputs.sprint=false;}
    }

    private void QuitGame()
    {
        Time.timeScale=1f;AudioListener.pause=false;Cursor.visible=true;Cursor.lockState=CursorLockMode.None;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying=false;
#else
        Application.Quit();
#endif
    }

    private void SetStatus(string message){if(statusText!=null)statusText.text=message;}
    private float GetFloat(string key,float fallback){return ParseFloat(GetWorking(key,fallback.ToString()),fallback);}
    private bool GetBool(string key,bool fallback){return GetWorking(key,fallback?"true":"false")=="true";}
    private static float ParseFloat(string value,float fallback){float result;return float.TryParse(value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out result)?result:fallback;}
    private static int ParseInt(string value,int fallback){int result;return int.TryParse(value,out result)?result:fallback;}
    private static FullScreenMode ParseWindowMode(string mode){return mode=="Fullscreen"?FullScreenMode.ExclusiveFullScreen:mode=="Windowed"?FullScreenMode.Windowed:FullScreenMode.FullScreenWindow;}

    private GameObject MakePanel(Transform parent,string name,Color color)
    {GameObject go=new GameObject(name,typeof(RectTransform),typeof(Image));go.transform.SetParent(parent,false);go.GetComponent<Image>().color=color;return go;}
    private Text MakeText(Transform parent,string value,int size,TextAnchor anchor,Color color,Vector2 position,Vector2 dimensions,Vector2 anchorMin,Vector2 anchorMax)
    {
        GameObject go=new GameObject("Text - "+(value.Length>18?value.Substring(0,18):value),typeof(RectTransform),typeof(CanvasRenderer),typeof(Text));go.transform.SetParent(parent,false);
        Text text=go.GetComponent<Text>();text.font=uiFont;text.text=value;text.fontSize=size;text.alignment=anchor;text.color=color;text.raycastTarget=false;text.horizontalOverflow=HorizontalWrapMode.Wrap;text.verticalOverflow=VerticalWrapMode.Overflow;
        RectTransform r=text.rectTransform;r.anchorMin=anchorMin;r.anchorMax=anchorMax;r.pivot=new Vector2(anchorMin.x==anchorMax.x?anchorMin.x:.5f,anchorMin.y==anchorMax.y?anchorMin.y:.5f);r.anchoredPosition=position;r.sizeDelta=dimensions;return text;
    }
    private Button MakeButton(Transform parent,string label,Action click,Vector2 size,bool primary=false)
    {
        GameObject go=new GameObject(label+" Button",typeof(RectTransform),typeof(Image),typeof(Button));go.transform.SetParent(parent,false);Image image=go.GetComponent<Image>();image.color=primary?Gold:new Color(.04f,.09f,.12f,1);
        Button button=go.GetComponent<Button>();button.targetGraphic=image;button.onClick.AddListener(()=>click());ColorBlock colors=button.colors;colors.normalColor=primary?Gold:new Color(.04f,.09f,.12f,1);colors.highlightedColor=primary?new Color(.95f,.76f,.43f,1):new Color(.14f,.26f,.31f,1);colors.pressedColor=new Color(.03f,.06f,.08f,1);button.colors=colors;
        Text text=MakeText(go.transform,label,13,TextAnchor.MiddleCenter,primary?new Color(.10f,.08f,.045f,1):TextColor,Vector2.zero,Vector2.zero,Vector2.zero,Vector2.one);Stretch(text.rectTransform);
        RectTransform buttonRect=go.GetComponent<RectTransform>();buttonRect.sizeDelta=size;
        LayoutElement le=go.AddComponent<LayoutElement>();le.minWidth=size.x;le.preferredWidth=size.x;le.minHeight=size.y;le.preferredHeight=size.y;return button;
    }
    private static void Stretch(RectTransform rect){rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=Vector2.zero;rect.offsetMax=Vector2.zero;}
}
