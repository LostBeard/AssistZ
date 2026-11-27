namespace AssistZ.Audio
{
    /// <summary>
    /// The open-set probe as a veto over the shipped probe (docs/PLAN.md, "The veto", 2026-11-27). The shipped probe knows 8 classes, so a sound it never
    /// learned goes to the nearest: on the game's own sound bank 13% of sounds that are not gunfire came out gunfire and 27% of sounds that are not infected came
    /// out "infected, agroed". The open-set probe (models/open-probe.json, Lab/veto_cv.py) learned 23 kinds from the whole sound bank. When the shipped name
    /// would reach the radar and the open-set probe says, with probability at least <see cref="Bar"/>, that the sound is a source of no threat, the sound gets
    /// no name. On held-out kinds of sound: false gunfire 12.6% to 1.8% at -6 dB, false agroed 27% to 2.1%, false gas strike 15.5% to 4.0% (limit 2: failed),
    /// unseen guns' shots 86.3% to 84.1%; on the lab's real game mixes 1 shot of 127 and 1 agroed infected of 223 lost. Outside the game (ESC-50) it helps less:
    /// clapping and fireworks still come out gunfire.
    /// Weather and ambience never veto: they are backgrounds, and a real sound under rain comes out "weather" (20 real agroed infected and 5 real shots lost in
    /// rain when they did).
    /// </summary>
    public static class OpenSetVeto
    {
        /// <summary>The open-set probe's probability that vetoes, chosen on validation kinds of sound: the lowest at which unseen guns lose no more than 2 points.</summary>
        public const float Bar = 0.3f;

        /// <summary>What a vetoed sound is called: it has no name, so it is not on the radar or the list (<c>?all=1</c> lists it).</summary>
        public const string Unnamed = "unnamed";

        /// <summary>Open-set classes that are sources of no threat.</summary>
        static readonly HashSet<string> NoThreat = new() { "footsteps", "voice", "player_action", "animal", "door", "birds", "water", "world_object", "vehicle", "music", "gun_handling", "infected_voice" };

        /// <summary>The open-set class that would veto, or null: its most probable class, when that is a source of no threat at probability <see cref="Bar"/> or more.</summary>
        public static string? VetoingClass(IReadOnlyList<string> classes, IReadOnlyList<float> probabilities)
        {
            int top = 0;
            for (int c = 1; c < probabilities.Count; c++) if (probabilities[c] > probabilities[top]) top = c;
            return probabilities[top] >= Bar && NoThreat.Contains(classes[top]) ? classes[top] : null;
        }

        /// <summary>Whether a class that vetoes takes this name away. Only names that reach the radar are vetoed; an infected's voice never takes away "infected, agroed".</summary>
        public static bool Vetoes(string? label, string? vetoingClass)
        {
            if (vetoingClass == null || label == null) return false;
            return label switch
            {
                "gunshot" or "automatic fire" or "gas strike" or "heli crash" => true,
                "infected attack" => vetoingClass != "infected_voice",
                _ => false,
            };
        }

        /// <summary>The label to show: <see cref="Unnamed"/> when vetoed, otherwise the label.</summary>
        public static string? Apply(string? label, string? vetoingClass) => Vetoes(label, vetoingClass) ? Unnamed : label;
    }
}
