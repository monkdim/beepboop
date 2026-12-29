using System.Linq;
using System.Numerics;
using Dalamud.Interface.Windowing;
using Dalamud.Bindings.ImGui;
using OneTwoPunch.Core.Engine;
using OneTwoPunch.Core.Jobs;
using OneTwoPunch.Core.Jobs.Healers;
using OneTwoPunch.Core.Model;
using OneTwoPunch.Plugin.Services;

namespace OneTwoPunch.Plugin.UI;

public sealed class ConfigWindow(
    Configuration config,
    PotionTracker potions,
    Func<IJobRotation?> currentJob,
    Func<IReadOnlyDictionary<uint, VerificationReport>> reports,
    Func<bool> isArmed)
    : Window("One Two Punch", ImGuiWindowFlags.AlwaysAutoResize)
{
    public override void Draw()
    {
        var enabled = config.Enabled;
        if (ImGui.Checkbox("Enabled", ref enabled))
        {
            config.Enabled = enabled;
            config.Save();
        }

        ImGui.SameLine();
        ImGui.TextDisabled("(combat actions follow your keypresses)");

        ImGui.Separator();

        if (ImGui.BeginTabBar("##twobutton"))
        {
            if (ImGui.BeginTabItem("Rotation"))
            {
                DrawRotationTab();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Potion"))
            {
                DrawPotionTab();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Display"))
            {
                DrawDisplayTab();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Setup"))
            {
                DrawSetupTab();
                ImGui.EndTabItem();
            }

            ImGui.EndTabBar();
        }
    }

    private void DrawRotationTab()
    {
        ImGui.TextDisabled("How much the button is allowed to ask of you.");
        ImGui.Spacing();

        var weave = (int)config.WeaveStyle;
        if (ImGui.Combo("Off-globals per GCD", ref weave,
                "None - globals only, lowest effort\0One - the accessible default\0Two - highest damage\0"))
        {
            config.WeaveStyle = (WeaveStyle)weave;
            config.Save();
        }

        Help("Off-globals are the abilities that do not use the global cooldown. Fitting two "
             + "of them into every gap is where most of a rotation's button presses come from. "
             + "On 'One' you lose a little damage and a lot of typing.\n\n"
             + "Your choice is a limit on every job, including Viper. One weave may leave "
             + "some of Viper's follow-up attacks unused. Choose Two only if it is comfortable "
             + "for you. Changes apply while you play.");

        var hold = config.SuggestionHoldSeconds;
        if (ImGui.SliderFloat("Hold suggestions for", ref hold, 0f, 0.5f, "%.2f s"))
        {
            config.SuggestionHoldSeconds = hold;
            config.Save();
        }

        Help("Stops the icon changing under your hand while you are reaching for the key. "
             + "The hold is dropped instantly if the action stops being usable, so it can "
             + "never cause a wasted press.");

        var margin = config.WeaveSafetyMargin;
        if (ImGui.SliderFloat("Weave safety margin", ref margin, 0f, 0.5f, "%.2f s"))
        {
            config.WeaveSafetyMargin = margin;
            config.Save();
        }

        Help("Extra head-room before an off-global is offered. Raise it if you play on a high "
             + "ping or find yourself clipping the global cooldown.");

        ImGui.Spacing();

        Toggle("Use the scripted opener", ref config.UseOpener,
            "Walks the job's opening sequence at the pull. Abandons it the moment you press "
            + "something else, and never starts one mid-fight.");

        Toggle("Stow during rotation gaps", ref config.StowDuringRotationGaps,
            "Sheaths your weapon after your action animation when the GCD is running and "
            + "your rotation has no weave available. Your next attack or cast draws it again. "
            + "Sheathing pauses auto-attacks and can reduce damage, especially on tanks and melee jobs.");

        Toggle("AoE button falls back to single target", ref config.AoeFallsBackToSingleTarget,
            "When too few enemies are in range, the AoE button uses the single-target rotation "
            + "instead of a weak AoE combo. How few is the job's call: two for most, three "
            + "for Viper, whose area combos only gain at three.\n\n"
            + "Off by default, so the AoE button always shows the AoE rotation. That is what "
            + "makes it testable: a striking dummy is one enemy, so with this on you could "
            + "never see the AoE list at all without joining a party first.");

        Toggle("Heal yourself when hurt", ref config.SuggestSelfHeal,
            "Melee jobs only. Second Wind takes the first weave slot going once your health "
            + "drops below the mark, ahead of the rotation. It is a two minute cooldown that "
            + "spends most of a fight doing nothing, and spotting the moment to press it is "
            + "the sort of attention this is meant to save you.");

        if (config.SuggestSelfHeal)
        {
            var heal = config.SelfHealBelowHp * 100f;
            if (ImGui.SliderFloat("Heal below", ref heal, 20f, 95f, "%.0f%% health"))
            {
                config.SelfHealBelowHp = heal / 100f;
                config.Save();
            }
        }

        Toggle("Suggest True North for positionals", ref config.SuggestPositionalRescue,
            "Offers True North when the next hit wants a flank or rear position you are not "
            + "standing in. For anyone who cannot reliably reposition.");

        if (config.SuggestPositionalRescue)
        {
            var window = config.PositionalRescueWindow;
            if (ImGui.SliderFloat("Rescue when the global is within", ref window, 0.7f, 2.0f, "%.1fs"))
            {
                config.PositionalRescueWindow = window;
                config.Save();
            }

            Help("How long you get to walk there yourself before True North is offered. Low "
                 + "and it only arrives when there is genuinely no time left, so charges stay "
                 + "banked for the moments you cannot turn at all. High and it comes early and "
                 + "often. There is no right answer - it is your reaction time, not the "
                 + "game's, so set it to what you can actually make.");
        }

        Toggle("Hold burst during downtime", ref config.HoldBurstDuringDowntime,
            "Stops raid buffs and big cooldowns being suggested while the boss is untargetable.");

        Toggle("Detect positionals", ref config.DetectPositionals,
            "Reads the target's facing. Only feeds the positional hint - turning it off never "
            + "changes which abilities the rotation picks.");

        ImGui.Separator();

        Toggle("Aetherial Manipulation jumps to the tank", ref config.AetherialManipulationToTank,
                "Black Mage. Pressing Aetherial Manipulation with the boss targeted normally does "
                + "nothing, because it wants a party member. With this on, that press is pointed at "
                + "the tank instead.\n\n"
                + "This edits a press you made rather than answering a question the game asked, "
                + "which is why it is off unless you say so. It never presses anything itself, and a "
                + "press that already has a party member targeted is left alone.\n\n"
                + "Takes effect next time the plugin arms.");

        ImGui.Separator();

        Toggle("Hold still while casting", ref config.LockMovementWhileCasting,
            "Stops movement input from cancelling a cast, and lets go in time to slidecast - "
            + "the last part of a cast is already committed, so you can walk out of it.\n\n"
            + "Turning is never blocked, only walking, so the camera and your facing still "
            + "work while held.\n\n"
            + "Read this one before you use it: being held still at the wrong moment is a "
            + "death, not a lost cast. It is the only thing here that takes something away "
            + "from you rather than telling you something.\n\n"
            + "Takes effect next time the plugin arms.");

        if (config.LockMovementWhileCasting)
        {
            var window = config.SlidecastWindowSeconds;
            if (ImGui.SliderFloat("Slidecast window", ref window, 0.2f, 1.0f, "%.2fs"))
            {
                config.SlidecastWindowSeconds = window;
                config.Save();
            }

            Help("How much of the end of a cast to treat as already committed. Higher lets go "
                 + "sooner and is safer; lower holds you longer and protects more casts.");
        }
    }

    private void DrawPotionTab()
    {
        ImGui.TextWrapped(
            "A potion is an item, not an action, so the button cannot become one - and "
            + "pressing it for you would make this an automation plugin. What it can do is "
            + "tell you the exact weave window to pop it in, having already checked it is "
            + "off cooldown and that it fits without clipping your global cooldown.");
        ImGui.Spacing();
        ImGui.TextDisabled("Bind your potion to one spare key. It is one press every few minutes.");
        ImGui.Separator();

        Toggle("Prompt me for a potion", ref config.PotionEnabled);

        if (!config.PotionEnabled)
            return;

        var options = potions.Options;
        var current = potions.NameOf(config.PotionItemId);

        if (ImGui.BeginCombo("Potion", current))
        {
            _potionFilter ??= string.Empty;
            ImGui.SetNextItemWidth(220f);
            ImGui.InputTextWithHint("##potionfilter", "search", ref _potionFilter, 64);

            var shown = 0;
            foreach (var option in options)
            {
                if (_potionFilter.Length > 0
                    && !option.Name.Contains(_potionFilter, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (shown++ > 60)
                    break;

                if (!ImGui.Selectable(option.Name, option.ItemId == config.PotionItemId))
                    continue;

                config.PotionItemId = option.ItemId;
                config.Save();
            }

            ImGui.EndCombo();
        }

        Help("Read from the game's own item list, so a new tier appears here without a "
             + "plugin update.");

        Toggle("Prefer high quality", ref config.PotionPreferHq,
            "Uses the HQ version when you are carrying one.");

        Toggle("Prompt during the opener", ref config.PotionInOpener,
            "Prompts at the job's opener potion point - the first weave window where it "
            + "lines up with your burst.");

        Toggle("Prompt on burst windows", ref config.PotionOnBurst,
            "Prompts whenever your burst buff is up and the potion is off cooldown. Jobs "
            + "whose burst is marked by a debuff on the target rather than a buff on you "
            + "only use the opener prompt.");
    }

    private string? _potionFilter;

    private void DrawDisplayTab()
    {
        Toggle("Show the next-action display", ref config.ShowPreview,
            "A large, readable panel showing what each button currently is.");

        Toggle("Show what comes after", ref config.ShowNextGcd,
            "Also shows the next global cooldown, so you can see one step ahead.");

        Toggle("Show the reason", ref config.ShowReason,
            "A short line explaining why the engine picked this action.");

        Toggle("Show the positional banner", ref config.ShowPositionalBanner,
            "A large banner telling you which side of the target to stand on for the coming "
            + "global cooldown - a beat before you need to be there, not as it comes up. It "
            + "goes quiet as soon as you are standing correctly.");

        Toggle("Show the potion prompt", ref config.ShowPotionPrompt,
            "A large banner when it is the moment to pop your potion.");

        Toggle("Only show in combat", ref config.ShowPreviewOnlyInCombat);

        Toggle("Lock in place", ref config.LockPreviewWindow,
            "Removes the background and stops the panel being dragged.");

        var scale = config.PreviewScale;
        if (ImGui.SliderFloat("Size", ref scale, 0.8f, 4f, "%.1fx"))
        {
            config.PreviewScale = scale;
            config.Save();
        }
    }

    private void DrawSetupTab()
    {
        var job = currentJob();

        if (job is null)
        {
            // These are three different situations and telling them apart matters: the first
            // is something you fix in one keystroke, and it used to be reported as the third.
            if (!isArmed())
            {
                ImGui.TextWrapped(
                    "Not running yet. Type /otp arm in chat to start it for this session - it "
                    + "deliberately does nothing until you do, and is inert again next time the "
                    + "game starts.");
            }
            else if (reports().Values.Any(r => !r.IsSafeToRun))
            {
                ImGui.TextWrapped(
                    "This job is switched off because some of its action ids could not be matched "
                    + "against the game's own data. Run /otp verify for the list.");
            }
            else
            {
                ImGui.TextWrapped(
                    "Your current job is not supported yet. One Two Punch only touches jobs it has a "
                    + "rotation for - everything else behaves exactly as it always did.");
            }

            return;
        }

        if (job is SageRotation)
        {
            Toggle("Sage 16-button controller layout", ref config.SageControllerLayout,
                "Combines shields on Diagnosis and Prognosis, Zoe on Pneuma and Swiftcast on Egeiro. "
                + "Turning this off restores those four native actions and keeps the original healing buttons.");
            Toggle("Allow Pneuma for Sage AoE damage", ref config.SageAoePneuma,
                "Uses Pneuma if another nearby enemy is in line with your target. Leave off to save it for healing.");
            ImGui.Spacing();
        }

        var controller = job is SageRotation && config.SageControllerLayout;
        var extras = job.ActiveExtraCount(config.SageControllerLayout);
        if (controller)
            DrawSageControllerLayout();
        else
        {
            ImGui.TextWrapped($"Put these actions on your hotbar for {job.Name}.");
            ImGui.Spacing();

            ImGui.BulletText($"Single target:  {job.SingleTargetButton.Name}");
            ImGui.BulletText($"AoE:            {job.AoeButton.Name}");

            foreach (var extra in job.ExtraButtons.Take(extras))
                ImGui.BulletText($"{extra.Name}:{new string(' ', Math.Max(1, 15 - extra.Name.Length))}{extra.Host.Name}");
        }

        if (extras > 0 && (!controller || ImGui.CollapsingHeader("Healing priorities")))
        {
            ImGui.Spacing();
            if (!controller)
                ImGui.TextWrapped("Additional buttons and their priorities");

            foreach (var extra in job.ExtraButtons.Take(extras))
            {
                ImGui.Spacing();
                ImGui.TextColored(new Vector4(1f, 0.85f, 0.4f, 1f), extra.Name);
                ImGui.SameLine();
                ImGui.TextWrapped(extra.Purpose);
            }
        }

        ImGui.Spacing();
        if (controller)
            ImGui.TextWrapped("Press once per action. A shield takes two presses when Eukrasia is off. "
                + "An unavailable heal stays idle.");
        else
            ImGui.TextWrapped(
                "Their icons will change as you play to show the action that is correct right now. "
                + "Pressing one casts exactly what the icon shows, once.");

        ImGui.Separator();
        ImGui.TextDisabled("Action data");

        if (reports().TryGetValue(job.JobId, out var report))
        {
            if (report.UnresolvedCount > 0)
            {
                ImGui.TextColored(new Vector4(1f, 0.35f, 0.35f, 1f),
                    $"{report.UnresolvedCount} action id(s) could not be matched. This job is switched off.");
            }
            else if (report.RepairedCount > 0)
            {
                ImGui.TextColored(new Vector4(1f, 0.78f, 0.25f, 1f),
                    $"{report.RepairedCount} id(s) were out of date and have been corrected automatically.");
            }
            else
            {
                ImGui.TextColored(new Vector4(0.4f, 0.9f, 0.4f, 1f), "All action ids check out.");
            }

            ImGui.TextDisabled("Run /otp verify after a patch, or to paste into a bug report.");
        }
    }

    private static void DrawSageControllerLayout()
    {
        ImGui.TextUnformatted("Place these 16 actions anywhere on your hotbar.");
        ImGui.TextWrapped("Use the highest Dosis, Dyskrasia and Physis upgrades you have learned.");
        const ImGuiTableFlags table = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV
            | ImGuiTableFlags.SizingFixedFit;
        if (ImGui.BeginTable("##sage-actions", 2, table))
        {
            ImGui.TableSetupColumn("Action");
            ImGui.TableSetupColumn("What it does", ImGuiTableColumnFlags.WidthFixed, ImGui.GetFontSize() * 21f);
            ImGui.TableHeadersRow();
            Spell("Dosis", "Single-target damage rotation.");
            Spell("Dyskrasia", "Area damage rotation for enemy groups.");
            Spell("Druochole", "Heal one ally. Falls back to Diagnosis.");
            Spell("Ixochole", "Heal the party. Falls back to Prognosis.");
            Spell("Diagnosis", "Use Eukrasia, then shield one ally.");
            Spell("Prognosis", "Use Eukrasia, then shield the party.");
            Spell("Soteria", "Assign Kardia once, then boost its healing.");
            Spell("Physis", "Heal the party over time.");
            Spell("Kerachole", "Reduce party damage taken. Adds regen at level 78.");
            Spell("Taurochole", "Heal one ally and reduce damage they take.");
            Spell("Holos", "Heal and shield the party, reducing damage taken.");
            Spell("Pneuma", "Use Zoe if ready, then hit an enemy and heal the party.");
            Spell("Egeiro", "Swiftcast if ready, then raise a fallen ally.");
            Spell("Esuna", "Remove a cleansable debuff from an ally.");
            Spell("Icarus", "Dash to an ally or enemy.");
            Spell("Sprint", "Run faster.");
            ImGui.EndTable();
        }

        if (!ImGui.CollapsingHeader("Suggested controller positions"))
            return;

        if (ImGui.BeginTable("##sage-cross-hotbar", 3, table))
        {
            ImGui.TableSetupColumn("Button");
            ImGui.TableSetupColumn("R2");
            ImGui.TableSetupColumn("L2");
            ImGui.TableHeadersRow();
            Row("Cross", "Dosis", "Druochole");
            Row("Circle", "Dyskrasia", "Ixochole");
            Row("Square", "Icarus", "Diagnosis (shield)");
            Row("Triangle", "Sprint", "Prognosis (group shield)");
            Row("D-pad up", "Kerachole", "Soteria (Kardia)");
            Row("D-pad down", "Taurochole", "Physis");
            Row("D-pad left", "Holos", "Esuna");
            Row("D-pad right", "Pneuma (Zoe)", "Egeiro (Swiftcast)");
            ImGui.EndTable();
        }

        ImGui.TextWrapped("Keep Haima, Panhaima, Philosophia, Krasis, Pepsis, Rescue, Surecast "
            + "and Limit Break on a second bar.");
        ImGui.Spacing();

        static void Spell(string name, string purpose)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(name);
            ImGui.TableNextColumn();
            ImGui.TextWrapped(purpose);
        }

        static void Row(string button, string right, string left)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(button);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(right);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(left);
        }
    }

    private static void Help(string text)
    {
        ImGui.SameLine();
        ImGui.TextDisabled("(?)");

        if (!ImGui.IsItemHovered())
            return;

        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * 28f);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
    }

    private void Toggle(string label, ref bool value, string? help = null)
    {
        if (ImGui.Checkbox(label, ref value))
            config.Save();

        if (help is not null)
            Help(help);
    }
}
