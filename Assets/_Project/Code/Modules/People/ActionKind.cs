namespace TheEmptying.Modules.People
{
    /// <summary>
    /// R10: every kind of action a person can be doing. Idle and Walk are
    /// the only two for now; Chop, Build, Haul, Sleep and others are meant
    /// to be added here later without the action system itself (picking
    /// the next action, tracking progress, saving) needing to change.
    /// </summary>
    public enum ActionKind
    {
        Idle,
        Walk,

        /// <summary>R11: waiting inside a building (the keep, at founding) for their turn to head out - not drawn, and never ends on its own; only the keep-exit timer ends it.</summary>
        InsideBuilding,

        /// <summary>R13: eating one grub from a stockpile or a home stash - a short, fixed-duration action (DurationTicks, like Idle).</summary>
        Eating,

        /// <summary>R13: digging one grub at a mound - duration is the resource's harvest time blended by skill (DurationTicks, like Idle). Grants experience in SkillId.</summary>
        Digging,

        /// <summary>R15: gathering a stick or rock (and maybe a bonus flint) from the ground near a tree or stone deposit - duration is the resource's gather time blended by skill (DurationTicks, like Digging). Grants experience in SkillId.</summary>
        Gathering,

        /// <summary>R17: drinking at a pond's edge - a short, fixed-duration action (DurationTicks, like Eating). Fills thirst to full and takes 1 drink from the pond.</summary>
        Drinking,

        /// <summary>R23: picking up a loose item pile off the ground - duration is a placeholder time blended by Hauling skill (DurationTicks, like Digging). Grants experience in SkillId.</summary>
        Haul,

        /// <summary>R25/R26a: sleeping on the ground (homeless, or caught away from home at zero energy) - duration is computed once at start from how much energy needs restoring at the (half-speed, ground) restore rate (DurationTicks, like Eating). Restores energy to full on completion; never interrupted except by hunger or thirst reaching zero.</summary>
        Sleeping,

        /// <summary>R26a: sleeping at home, inside the building - not drawn and holding no cell, so the door stays free the whole time (same convention as InsideBuilding). Duration is computed the same way as Sleeping, at the full (at-home) restore rate; unlike InsideBuilding, ends on its own (or early, on hunger or thirst reaching zero) and then waits for the door to be free before stepping back out through it.</summary>
        SleepingInside,

        /// <summary>R28: working on a construction site - duration is one fixed Unskilled-equivalent work chunk, blended by Construction skill (DurationTicks, like Digging). Grants experience in SkillId; how much of the site's own work it's worth is applied on completion, not baked into the duration.</summary>
        Build
    }
}
