using Dalamud.Configuration;
using OneTwoPunch.Core.Model;

namespace OneTwoPunch.Plugin;

/// <summary>
/// Settings are plain fields rather than properties so the ImGui widgets can bind to them
/// directly with <c>ref</c>.
/// </summary>
[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = CurrentVersion;

    /// <summary>
    /// Bumped whenever a stored setting needs bringing forward. See <see cref="Migrate"/>.
    /// </summary>
    public const int CurrentVersion = 2;

    /// <summary>
    /// Brings a config written by an older build forward, and returns true if anything
    /// changed so the caller knows to save.
    /// <para>
    /// Version 2 turns the AoE fallback off. Changing a default only ever helps a fresh
    /// install, and this one is not a preference so much as a way of making the AoE button
    /// checkable at all: a striking dummy is one enemy, so with the fallback on the AoE
    /// rotation could not be seen without joining a party first. The toggle is still there
    /// for anyone who wants the old behaviour back.
    /// </para>
    /// </summary>
    public bool Migrate()
    {
        if (Version >= CurrentVersion)
            return false;

        if (Version < 2)
            AoeFallsBackToSingleTarget = false;

        Version = CurrentVersion;
        return true;
    }

    /// <summary>Master switch. When off the hook passes every action straight through.</summary>
    public bool Enabled = true;

    /// <summary>Last welcome/changelog version acknowledged by this installation.</summary>
    public string LastSeenVersion = string.Empty;

    public bool NeedsWelcome(string version) => LastSeenVersion != version;

    public void AcknowledgeWelcome(string version)
    {
        if (!NeedsWelcome(version))
            return;
        LastSeenVersion = version;
        Save();
    }

    [field: NonSerialized]
    public event Action? Changed;

    // ---- Rotation behaviour (mirrors RotationSettings) --------------------

    public WeaveStyle WeaveStyle = WeaveStyle.Single;

    public bool UseOpener = true;

    public bool StowDuringRotationGaps;

    public bool AoeFallsBackToSingleTarget;

    public bool SageControllerLayout;

    public bool SageAoePneuma;

    public bool SuggestSelfHeal = true;

    public float SelfHealBelowHp = 0.75f;

    public bool SuggestPositionalRescue = true;

    /// <summary>How close the next global has to be before a positional is rescued.</summary>
    public float PositionalRescueWindow = 0.8f;

    public bool HoldBurstDuringDowntime = true;

    public float SuggestionHoldSeconds = 0.15f;

    public float WeaveSafetyMargin = 0.10f;

    /// <summary>
    /// Positional detection depends on reading the target's facing, which is the least
    /// certain thing the plugin does. Turning it off only costs the True North hint.
    /// </summary>
    public bool DetectPositionals = true;

    /// <summary>
    /// Whether a press of Aetherial Manipulation with no party member targeted is pointed at
    /// the tank rather than refused.
    /// <para>
    /// Off by default. It edits a press the player made rather than answering a question the
    /// game asked, which is a different bargain from everything else here, so it is opted
    /// into rather than assumed.
    /// </para>
    /// </summary>
    public bool AetherialManipulationToTank;

    /// <summary>
    /// Whether movement is held while a cast is in flight, releasing in time to slidecast.
    /// <para>
    /// Off by default, and the most consequential thing here: held still at the wrong moment
    /// is a death, not a lost global. Opted into deliberately or not at all.
    /// </para>
    /// </summary>
    public bool LockMovementWhileCasting;

    /// <summary>
    /// How much of the end of a cast is already committed, in seconds - the slidecast window.
    /// <para>
    /// Half a second is the usual figure and errs toward letting go early: releasing too soon
    /// costs nothing but a step, while releasing too late cancels the cast the lock existed to
    /// protect.
    /// </para>
    /// </summary>
    public float SlidecastWindowSeconds = 0.5f;

    // ---- Potion ----------------------------------------------------------

    public bool PotionEnabled;

    /// <summary>Item id of the chosen potion. Zero means none picked yet.</summary>
    public uint PotionItemId;

    /// <summary>Use the high quality version when the player is carrying one.</summary>
    public bool PotionPreferHq = true;

    public bool PotionInOpener = true;

    public bool PotionOnBurst = true;

    // ---- Heads-up display ------------------------------------------------

    public bool ShowPreview = true;

    /// <summary>Also show the GCD that comes after the current suggestion.</summary>
    public bool ShowNextGcd = true;

    /// <summary>Show the one-line reason the engine picked this action.</summary>
    public bool ShowReason = true;

    /// <summary>Show a banner when it is the moment to pop a potion.</summary>
    public bool ShowPotionPrompt = true;

    /// <summary>
    /// Show a large banner telling you which side of the target to stand on for the coming
    /// global cooldown. On by default: positionals are the part of melee that costs the most
    /// damage when hands are the bottleneck, and a warning a global early is the difference
    /// between making one and missing it.
    /// </summary>
    public bool ShowPositionalBanner = true;

    /// <summary>Icon scale for the preview window. Large by default; this is the point.</summary>
    public float PreviewScale = 1.6f;

    public bool LockPreviewWindow;

    public bool ShowPreviewOnlyInCombat = true;

    // ---- Diagnostics -----------------------------------------------------

    public bool VerboseLogging;

    public RotationSettings ToRotationSettings() => new()
    {
        WeaveStyle = WeaveStyle,
        UseOpener = UseOpener,
        AoeFallsBackToSingleTarget = AoeFallsBackToSingleTarget,
        SageControllerLayout = SageControllerLayout,
        SageAoePneuma = SageAoePneuma,
        SuggestSelfHeal = SuggestSelfHeal,
        SelfHealBelowHp = SelfHealBelowHp,
        SuggestPositionalRescue = SuggestPositionalRescue,
        PositionalRescueWindow = PositionalRescueWindow,
        HoldBurstDuringDowntime = HoldBurstDuringDowntime,
        SuggestionHoldSeconds = SuggestionHoldSeconds,
        WeaveSafetyMargin = WeaveSafetyMargin,
        PotionEnabled = PotionEnabled && PotionItemId != 0,
        PotionInOpener = PotionInOpener,
        PotionOnBurst = PotionOnBurst,
    };

    public void Save()
    {
        Plugin.PluginInterface.SavePluginConfig(this);
        Changed?.Invoke();
    }
}
