using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Footstep playback using the project's existing footstep recordings plus
/// lightweight synthesized combat cues, so no external audio pack is required.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public class LastPawnAudioDirector : MonoBehaviour
{
    public AudioClip[] footstepClips;
    public AudioClip landingClip;
    [Range(0f, 1f)] public float footstepVolume = 0.48f;
    [Min(0.1f)] public float walkStepInterval = 0.46f;
    [Min(0.1f)] public float runStepInterval = 0.31f;

    private static LastPawnAudioDirector instance;
    private AudioSource footstepSource;
    private CharacterController characterController;
    private float nextFootstepTime;
    private bool wasGrounded;
    private AudioClip dodgeClip;
    private AudioClip bossSwingClip;
    private AudioClip bossImpactClip;
    private AudioClip bossChargeClip;
    private AudioClip teleportClip;
    private AudioClip playerHitClip;
    private AudioClip playerSwingClip;
    private AudioClip playerImpactClip;
    private AudioClip bossFootstepClip;
    private AudioClip rookArmorClatterClip;
    private static float sfxVolume = 1f;
    private static float musicVolume = 1f;
    private static readonly Dictionary<AudioSource, float> musicSourceBaseVolumes = new Dictionary<AudioSource, float>();
    public static float SfxVolume { get { return sfxVolume; } set { sfxVolume = Mathf.Clamp01(value); } }
    public static float MusicVolume { get { return musicVolume; } set { musicVolume = Mathf.Clamp01(value); ApplyMusicVolume(); } }
    public static float CameraShakeMultiplier { get; set; } = 1f;
    private AudioClip bossTelegraphClip;
    private AudioClip bossBladeReleaseClip;
    private AudioClip bossHeavyImpactClip;
    private AudioClip bossShockwaveClip;
    private AudioClip bossTendrilTelegraphClip;
    private AudioClip bossTendrilReleaseClip;
    private AudioClip bossTendrilImpactClip;
    private AudioClip doorHingeClip;
    private AudioClip doorCloseClip;
    private AudioClip doorLatchClip;
    private AudioClip chestOpenClip;
    private AudioClip pickupClip;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(this);
            return;
        }

        instance = this;
        footstepSource = GetComponent<AudioSource>();
        characterController = GetComponent<CharacterController>();
        wasGrounded = characterController != null && characterController.isGrounded;

        footstepSource.playOnAwake = false;
        footstepSource.loop = false;
        footstepSource.spatialBlend = 0.65f;
        footstepSource.volume = footstepVolume;
        footstepSource.minDistance = 2f;
        footstepSource.maxDistance = 28f;

        // Short layered procedural cues complement the project's recorded
        // footstep/landing clips without requiring a third-party sound pack.
        dodgeClip = MakeLayered("LastPawn_Dodge", 0.20f, 540f, 150f, 0.28f, 0.12f, 0.42f, 2.5f);
        bossSwingClip = MakeLayered("LastPawn_BossSwing", 0.31f, 440f, 82f, 0.34f, 0.2f, 0.42f, 2.4f);
        bossImpactClip = MakeLayered("LastPawn_BossImpact", 0.46f, 82f, 38f, 0.48f, 0.2f, 0.54f, 3.0f);
        bossChargeClip = MakeLayered("LastPawn_BossCharge", 0.6f, 75f, 460f, 0.25f, 0.27f, 0.2f, 1.8f);
        teleportClip = MakeLayered("LastPawn_Teleport", 0.42f, 250f, 980f, 0.25f, 0.3f, 0.25f, 2.7f);
        playerHitClip = MakeLayered("LastPawn_PlayerHit", 0.28f, 150f, 52f, 0.44f, 0.18f, 0.4f, 2.8f);
        playerSwingClip = MakeLayered("LastPawn_PlayerSwing", 0.22f, 690f, 180f, 0.24f, 0.18f, 0.5f, 2.1f);
        playerImpactClip = MakeLayered("LastPawn_PlayerImpact", 0.24f, 125f, 48f, 0.52f, 0.12f, 0.35f, 3.2f);
        bossFootstepClip = MakeLayered("LastPawn_BossFootstep", 0.22f, 62f, 36f, 0.62f, 0.12f, 0.18f, 3.2f);
        rookArmorClatterClip = MakeLayered("LastPawn_RookArmorClatter", 0.72f, 680f, 115f, 0.18f, 0.58f, 0.34f, 1.55f);
        bossTelegraphClip = MakeLayered("LastPawn_BossTelegraph", 0.48f, 118f, 760f, 0.18f, 0.34f, 0.12f, 1.35f);
        bossBladeReleaseClip = MakeLayered("LastPawn_BossBladeRelease", 0.24f, 880f, 155f, 0.23f, 0.38f, 0.34f, 2.1f);
        bossHeavyImpactClip = MakeLayered("LastPawn_BossHeavyImpact", 0.58f, 54f, 29f, 0.58f, 0.16f, 0.43f, 3.4f);
        bossShockwaveClip = MakeLayered("LastPawn_BossShockwave", 0.66f, 92f, 34f, 0.42f, 0.22f, 0.45f, 2.3f);
        bossTendrilTelegraphClip = MakeLayered("LastPawn_BossTendrilTelegraph", 0.52f, 205f, 690f, 0.2f, 0.4f, 0.27f, 1.5f);
        bossTendrilReleaseClip = MakeLayered("LastPawn_BossTendrilRelease", 0.29f, 740f, 105f, 0.2f, 0.43f, 0.4f, 2.2f);
        bossTendrilImpactClip = MakeLayered("LastPawn_BossTendrilImpact", 0.48f, 72f, 31f, 0.55f, 0.18f, 0.46f, 3.1f);
        doorHingeClip = MakeLayered("LastPawn_DoorHinge", 0.24f, 175f, 92f, 0.3f, 0.19f, 0.26f, 2.6f);
        doorCloseClip = MakeLayered("LastPawn_DoorClose", 0.20f, 210f, 74f, 0.32f, 0.15f, 0.28f, 2.9f);
        doorLatchClip = MakeLayered("LastPawn_DoorLatch", 0.10f, 860f, 330f, 0.12f, 0.32f, 0.15f, 3.3f);
        chestOpenClip = MakeLayered("LastPawn_ChestOpen", 0.32f, 165f, 78f, 0.38f, 0.2f, 0.32f, 2.6f);
        pickupClip = MakeLayered("LastPawn_Pickup", 0.18f, 520f, 980f, 0.2f, 0.42f, 0.18f, 2.8f);
    }

    private void Update()
    {
        if (characterController == null)
            characterController = GetComponent<CharacterController>();

        if (characterController == null)
            return;

        bool grounded = characterController.isGrounded;
        if (grounded && !wasGrounded && landingClip != null)
            footstepSource.PlayOneShot(landingClip, footstepVolume * 0.9f * SfxVolume);
        wasGrounded = grounded;

        if (!grounded)
            return;

        Vector3 horizontal = characterController.velocity;
        horizontal.y = 0f;

        if (horizontal.magnitude < 0.35f || Time.time < nextFootstepTime)
            return;

        if (footstepClips != null && footstepClips.Length > 0)
        {
            AudioClip clip = footstepClips[Random.Range(0, footstepClips.Length)];
            if (clip != null)
                footstepSource.PlayOneShot(clip, footstepVolume * SfxVolume);
        }

        bool running = horizontal.magnitude >= 5f;
        nextFootstepTime = Time.time + (running ? runStepInterval : walkStepInterval);
    }

    public static void PlaySfx(string eventName, Vector3 worldPosition, float volume = 1f)
    {
        if (instance == null || string.IsNullOrEmpty(eventName))
            return;

        AudioClip clip = instance.GetEventClip(eventName);
        if (clip == null)
            return;

        AudioSource.PlayClipAtPoint(clip, worldPosition, Mathf.Clamp01(volume * SfxVolume));
    }

    private AudioClip GetEventClip(string eventName)
    {
        switch (eventName)
        {
            case "Dodge": return dodgeClip;
            case "BossSwing": return bossSwingClip;
            case "BossImpact": return bossImpactClip;
            case "BossCharge": return bossChargeClip;
            case "Teleport": return teleportClip;
            case "PlayerHit": return playerHitClip;
            case "PlayerSwing": return playerSwingClip;
            case "PlayerImpact": return playerImpactClip;
            case "BossFootstep": return bossFootstepClip;
            case "RookStep": return bossFootstepClip;
            case "RookArmorClatter": return rookArmorClatterClip;
            case "BossTelegraph": return bossTelegraphClip;
            case "BossBladeRelease": return bossBladeReleaseClip;
            case "BossHeavyImpact": return bossHeavyImpactClip;
            case "BossShockwave": return bossShockwaveClip;
            case "BossTendrilTelegraph": return bossTendrilTelegraphClip;
            case "BossTendrilRelease": return bossTendrilReleaseClip;
            case "BossTendrilImpact": return bossTendrilImpactClip;
            case "DoorHinge": return doorHingeClip;
            case "DoorClose": return doorCloseClip;
            case "DoorLatch": return doorLatchClip;
            case "DoorOpen": return doorHingeClip;
            case "ChestOpen": return chestOpenClip;
            case "Pickup": return pickupClip;
            default: return null;
        }
    }

    public static void ApplyMusicVolume()
    {
        AudioSource[] sources = FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < sources.Length; i++)
        {
            AudioSource source = sources[i];
            if (source == null) continue;
            string objectName = source.gameObject.name.ToLowerInvariant();
            string clipName = source.clip != null ? source.clip.name.ToLowerInvariant() : string.Empty;
            // Music volume must not silently scale every looping ambience/SFX source.
            // Ambient, voice and UI categories are handled by the settings menu separately.
            if (!objectName.Contains("music") && !clipName.Contains("music")) continue;
            if (!musicSourceBaseVolumes.ContainsKey(source)) musicSourceBaseVolumes[source] = source.volume;
            source.volume = musicSourceBaseVolumes[source] * MusicVolume;
        }
    }

    private static AudioClip MakeLayered(string name, float duration,
        float startFrequency, float endFrequency, float fundamentalMix,
        float overtoneMix, float noiseMix, float decayPower)
    {
        const int sampleRate = 44100;
        int sampleCount = Mathf.Max(1, Mathf.CeilToInt(duration * sampleRate));
        float[] samples = new float[sampleCount];
        float phaseA = 0f;
        float phaseB = 0f;
        float filteredNoise = 0f;

        for (int i = 0; i < sampleCount; i++)
        {
            float t = (float)i / sampleCount;
            float shaped = t * t * (3f - 2f * t);
            float frequency = Mathf.Lerp(startFrequency, endFrequency, shaped);
            phaseA += (Mathf.PI * 2f * frequency) / sampleRate;
            phaseB += (Mathf.PI * 2f * (frequency * 2.13f + 41f)) / sampleRate;

            // Deterministic noise grains, gently low-pass filtered to create a
            // tactile transient/air layer without harsh digital white noise.
            float grain = Mathf.Sin(i * 12.9898f) * 0.55f +
                          Mathf.Sin(i * 78.233f) * 0.30f +
                          Mathf.Sin(i * 3.117f) * 0.15f;
            filteredNoise += (grain - filteredNoise) * 0.24f;

            float attack = Mathf.Clamp01(t / 0.025f);
            float release = Mathf.Pow(Mathf.Clamp01(1f - t), Mathf.Max(1.1f, decayPower));
            float body = Mathf.Sin(phaseA) * fundamentalMix;
            float metal = Mathf.Sin(phaseB) * overtoneMix;
            float air = filteredNoise * noiseMix;
            float transient = Mathf.Exp(-t * 48f) * (1f - t) * 0.12f;
            samples[i] = Mathf.Clamp((body + metal + air + transient) * attack * release, -1f, 1f);
        }

        AudioClip clip = AudioClip.Create(name, sampleCount, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;

        DestroyClip(dodgeClip);
        DestroyClip(bossSwingClip);
        DestroyClip(bossImpactClip);
        DestroyClip(bossChargeClip);
        DestroyClip(teleportClip);
        DestroyClip(playerHitClip);
        DestroyClip(playerSwingClip);
        DestroyClip(playerImpactClip);
        DestroyClip(bossFootstepClip);
        DestroyClip(rookArmorClatterClip);
        DestroyClip(bossTelegraphClip);
        DestroyClip(bossBladeReleaseClip);
        DestroyClip(bossHeavyImpactClip);
        DestroyClip(bossShockwaveClip);
        DestroyClip(bossTendrilTelegraphClip);
        DestroyClip(bossTendrilReleaseClip);
        DestroyClip(bossTendrilImpactClip);
        DestroyClip(doorHingeClip);
        DestroyClip(doorCloseClip);
        DestroyClip(doorLatchClip);
        DestroyClip(chestOpenClip);
        DestroyClip(pickupClip);
    }

    private static void DestroyClip(AudioClip clip)
    {
        if (clip != null)
            UnityEngine.Object.Destroy(clip);
    }
}
