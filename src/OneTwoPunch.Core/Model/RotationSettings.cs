namespace OneTwoPunch.Core.Model;

/// <summary>How aggressively the engine is allowed to pack off-globals into a GCD gap.</summary>
public enum WeaveStyle
{
    /// <summary>Never suggest an off-global while a GCD is available. Lowest APM.</summary>
    None = 0,

    /// <summary>At most one off-global per GCD window. The accessible default.</summary>
    Single = 1,

    /// <summary>Up to two off-globals per GCD window. Highest damage, highest APM.</summary>
    Double = 2,
}

/// <summary>
/// Tuning knobs. These are deliberately player-facing: the point of the plugin is that
/// somebody who cannot double-weave can turn double-weaving off and still play.
/// </summary>
public sealed record RotationSettings
{
    /// <summary>Weave budget per GCD window.</summary>
    public WeaveStyle WeaveStyle { get; set; } = WeaveStyle.Single;

    /// <summary>
    /// Animation lock assumed for an off-global we have not pressed yet. The real value is
    /// ~0.6s for most abilities; the engine budgets slightly more so a laggy frame does not
    /// turn a weave into a clipped GCD.
    /// </summary>
    public float AssumedAnimationLock { get; set; } = 0.65f;

    /// <summary>Extra head-room on top of the animation lock before a weave is offered.</summary>
    public float WeaveSafetyMargin { get; set; } = 0.10f;

    /// <summary>GCD remaining at or below which the GCD counts as "up".</summary>
    public float GcdReadyThreshold { get; set; } = 0.10f;

    /// <summary>
    /// Hold a suggestion on screen for at least this long before letting it change, so the
    /// icon does not flicker between two actions while somebody is reaching for the key.
    /// Set to zero to disable.
    /// </summary>
    public float SuggestionHoldSeconds { get; set; } = 0.15f;

    /// <summary>Run the job's scripted opener when combat starts.</summary>
    public bool UseOpener { get; set; } = true;

    /// <summary>
    /// How far into combat the opener may still start. Past this the fight is already under
    /// way - the plugin was loaded mid-pull, or somebody pulled early - and the priority
    /// list is the honest answer.
    /// </summary>
    public float OpenerGraceSeconds { get; set; } = 3f;

    /// <summary>
    /// When the AoE button is pressed and only one enemy is in range, fall back to the
    /// single-target rotation instead of suggesting a weak AoE GCD.
    /// <para>
    /// Off by default now. It is the friendlier behaviour in a dungeon and it makes the AoE
    /// button impossible to check: a striking dummy is one enemy, so the AoE list could
    /// never be seen at all without joining a party and hoping. A button that does what it
    /// says can be tested before it is trusted, which matters more.
    /// </para>
    /// </summary>
    public bool AoeFallsBackToSingleTarget { get; set; }

    /// <summary>Combine Sage shields, Zoe and Pneuma, and Swiftcast and Egeiro on four additional buttons.</summary>
    public bool SageControllerLayout { get; set; }

    /// <summary>Allow Sage to spend Pneuma for area damage.</summary>
    public bool SageAoePneuma { get; set; }

    /// <summary>Whether a hurt melee is told to heal itself.</summary>
    public bool SuggestSelfHeal { get; set; } = true;

    /// <summary>
    /// The health fraction at or below which a self-heal outranks the rotation.
    /// <para>
    /// Second Wind is two minutes of cooldown doing nothing most of the time, and noticing
    /// the moment to press it is exactly the sort of attention this plugin exists to not
    /// need. It takes the first weave slot going, which costs a little damage and is the
    /// point.
    /// </para>
    /// </summary>
    public float SelfHealBelowHp { get; set; } = 0.75f;

    /// <summary>
    /// Suggest True North (or the job equivalent) when the next GCD wants a positional the
    /// player is not standing in. For players who cannot reliably reposition.
    /// </summary>
    public bool SuggestPositionalRescue { get; set; } = true;

    /// <summary>
    /// How close the next global has to be before a positional is rescued, in seconds.
    /// <para>
    /// This used to be <see cref="AssumedAnimationLock"/> doubled, which answers a different
    /// question: "will an off-global fit in this weave window". Nobody ever chose 1.3 seconds
    /// as a repositioning deadline - it fell out of weave arithmetic and was then used to
    /// decide whether a player had run out of time to walk round a boss.
    /// </para>
    /// <para>
    /// It is a setting because the answer is different for different people, which is the
    /// whole point of this plugin. Wind it up and the rescue comes early and often; wind it
    /// down and it only arrives when there is genuinely no time left. The floor is just above
    /// the animation lock, because past that the weave clips the global it was rescuing.
    /// </para>
    /// </summary>
    public float PositionalRescueWindow { get; set; } = 0.8f;

    /// <summary>
    /// Do not suggest raid buffs or burst cooldowns while the boss is untargetable.
    /// </summary>
    public bool HoldBurstDuringDowntime { get; set; } = true;

    // ---- Potion ----------------------------------------------------------

    /// <summary>
    /// Prompt for a potion. A potion is an item, not an action, so the button itself cannot
    /// become one - see <see cref="Suggestion.PotionPrompt"/>. What the engine can do is
    /// tell you the exact weave window to pop it in.
    /// </summary>
    public bool PotionEnabled { get; set; }

    /// <summary>Prompt at the job opener's potion point.</summary>
    public bool PotionInOpener { get; set; } = true;

    /// <summary>Prompt whenever the job's burst window opens and the potion is off cooldown.</summary>
    public bool PotionOnBurst { get; set; } = true;

    /// <summary>Effective weave budget as a count.</summary>
    public int MaxWeavesPerGcd => (int)WeaveStyle;
}
