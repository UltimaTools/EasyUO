// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Globalization;

namespace EasyUO.Engine.Pathfinding
{
    /// <summary>How the walker drives the character.</summary>
    public enum WalkMode
    {
        /// <summary>Single steps (see <see cref="PathWalker"/>).</summary>
        Auto,

        /// <summary>The client's own pathfinder, one waypoint at a time.</summary>
        Client,

        /// <summary>The walk macro, one step at a time.</summary>
        Steps,
    }

    /// <summary>How a walk ended, or that it is still going.</summary>
    public enum WalkState
    {
        Idle,
        Walking,
        Arrived,
        Blocked,
        Failed,
        Timeout,
        Stopped,
        Link,
        NoClient,
    }

    /// <summary>Gets a line for every decision (PATH SET LOG).</summary>
    public delegate void WalkLog(string line);

    /// <summary>
    /// What the walker needs from a client: where the character is, the three ways to make it
    /// move, the journal, the objects near it, a clock and a sleep.
    ///
    /// Everything that touches the real client goes through this, so the interpreter implements it
    /// on the game client and the tests on a simulated one where time is simulated too -- a walk of
    /// minutes takes milliseconds.
    /// </summary>
    public abstract class WalkClient
    {
        /// <summary>
        /// The character: position, direction (0..7 as <c>#CharDir</c>) and facet. False without a
        /// client.
        /// </summary>
        public abstract bool Position(out int x, out int y, out int z, out int dir, out int facet);

        /// <summary>The client's own pathfinder.</summary>
        public abstract void PathFind(int x, int y, int z);

        /// <summary>One step (or a turn) in <paramref name="dir"/>.</summary>
        public abstract void Step(int dir);

        /// <summary>The open-door macro.</summary>
        public abstract void OpenDoor();

        /// <summary>
        /// <see cref="MarkJournal"/> remembers where the journal is; <see cref="CantGetThere"/>
        /// says whether the client has refused a PathFind since.
        /// </summary>
        public abstract void MarkJournal();

        public abstract bool CantGetThere();

        public abstract void LiveObjects(int x, int y, out LiveObj[] objects);

        /// <summary>Milliseconds.</summary>
        public abstract long Now();

        /// <summary>False: the script was stopped.</summary>
        public abstract bool Wait(uint ms);

        /// <summary>
        /// The client's own step check for each entry (walkrules' <c>TStepCheck</c>); false when it
        /// can't be asked or didn't answer (always here).
        /// </summary>
        public virtual bool CheckSteps(StepCheck[] checks)
        {
            return false;
        }

        /// <summary>Client mode works (true here).</summary>
        public virtual bool CanPathFind()
        {
            return true;
        }

        /// <summary>A search starts / ends (nothing here).</summary>
        public virtual void Busy(bool on)
        {
        }

        /// <summary>Interrupts a search (null here).</summary>
        public virtual Func<bool> StopFlag()
        {
            return null;
        }

        /// <summary>The character rides (false here).</summary>
        public virtual bool Mounted()
        {
            return false;
        }
    }

    /// <summary>
    /// Port of <c>uo/pathwalk.pas</c>: the pathfinder's walker. It follows a route of the planner
    /// (<see cref="PathPlanner"/>) on the live overlay (<see cref="LiveOverlay"/>) and replans when
    /// the world turns out to be different.
    ///
    /// Two ways to drive the character. Steps mode is the default (<see cref="WalkMode.Auto"/>):
    /// walked live on client_beta.exe 7.0.117.31, the client's own pathfinder kept ending its
    /// walks, taking its own way and being corrected by the server, and once left the character's
    /// position 3 tiles off until the next login, while single steps never went wrong and were
    /// only about 20% slower.
    ///
    ///   - client mode: the client's own pathfinder (event PathFind) walks to a waypoint taken from
    ///     our route. <see cref="ClientSearch"/> is that pathfinder as read from the client's code
    ///     (an A* where every step costs 1, a 3D straight-line estimate, 500 positions per try,
    ///     arrival within 8 of the height), run on our own model, so only a waypoint the client
    ///     should accept is sent. Waypoints stay within <see cref="MaxDist"/> tiles of the
    ///     character, never pass a door or a link, and come nearer (the lead halves) each time the
    ///     client answers "Can't get there"; when even a near one is refused, the next stretch is
    ///     walked in steps. A waypoint the client takes without a word but never starts walking to
    ///     is no better nearer: that stretch is walked in steps at once (seen on the beta when its
    ///     own position had drifted 3 tiles from the character's). The client's own walk also just
    ///     ends after a handful of steps (on client_beta.exe 7.0.117.31, with or without the
    ///     walker), ever sooner as it nears its target. So a fresh waypoint goes out every
    ///     <see cref="KeepAliveSteps"/> steps walked, and before the character reaches the last
    ///     one; a waypoint sent while it walks doesn't make it pause. A walk that ends early is not
    ///     a refusal: the walker sends the next waypoint from there or, within
    ///     <see cref="EndSteps"/> steps of the waypoint, takes those steps itself (the client also
    ///     stops next to a tile it can't reach, silently), and only a refused step makes a tile a
    ///     learned block.
    ///   - steps mode: one step at a time (the walk macro). The client takes a step at a time and
    ///     may drop a request that comes while one is under way, so steps go out
    ///     <see cref="StepGapMs"/> apart at least, and one the character hasn't moved for is sent
    ///     again after <see cref="ResendMs"/> (after <see cref="TurnWaitMs"/> when it only turned
    ///     the character). It counts as refused when the position still hasn't changed after
    ///     <see cref="StepWaitMs"/>. The client moves the character about one step's time after the
    ///     walk macro (live on client.exe: 190-230 ms on foot running, 95-125 ms mounted), so a
    ///     mounted character's steps go out <see cref="MountGapMs"/> apart instead
    ///     (<see cref="WalkClient.Mounted"/>, read at each refresh): at StepGapMs, a mounted run had
    ///     been held to a mounted walk's pace.
    ///
    /// Running: the client runs a walk-macro step (and its own pathfinder's) when its Always Run
    /// option is on, or when the real cursor rests away from the middle of the game view (it reads
    /// the cursor every 25 ms). The walker leaves that choice to the player; the path command's
    /// docs show how a script can make either happen.
    ///
    /// The walker replans from where the character is when a step is refused, when the refreshed
    /// overlay no longer allows the next <see cref="CheckAhead"/> steps, and when the character is
    /// off the route. A tile the character is put back off twice (back on the tile it just left,
    /// within <see cref="PUT_BACK_MS"/>: the server refused a step the client had already shown, as
    /// on the beta along a row of player houses) becomes a learned block too. When the client's
    /// walk ends off the route, the next stretch after the replan is walked in steps: there, the
    /// client's own way kept being corrected by the server. A walk that has got no closer to the
    /// goal for <see cref="ProgressMs"/> ends as failed, whatever it was doing. A replan first tries
    /// a short search that rejoins the route a little further on, then a full one. A refused cell
    /// becomes a learned block in the overlay, for <see cref="BlockLifeMs"/>.
    ///
    /// The client check: the overlay can't see everything the client holds (the house pieces of
    /// client.exe, custom-house designs), so the walker asks the client itself about the route
    /// ahead, through its own step check (<see cref="WalkClient.CheckSteps"/>, the tile query
    /// EasyUO's BlockInfo calls). That covers every step within <see cref="CheckDist"/> tiles of the
    /// character, each from the height of the one before, and a diagonal's two flanks. It runs
    /// after each refresh and after every new route. A tile the client refuses becomes a learned
    /// block before the character gets there, unless a door the walker opens or a mobile stands on
    /// it (the overlay deals with those). Then the cells round it are asked about too
    /// (<see cref="PROBE_RADIUS"/>), so a whole house is learned at once rather than a row per
    /// replan. A step the client lands at another height gets the client's height. Each question
    /// starts with the step onto the character's own tile; when the client refuses that, it hasn't
    /// loaded the area, and the whole answer is dropped.
    ///
    /// Doors: the overlay lets the route through a door at a small extra cost; the walker faces it
    /// and uses the open-door macro, up to twice, before it steps through. Links: the walker stands
    /// on the link's start and waits <see cref="LinkWaitMs"/> for the jump (a teleporter); after
    /// that it stops with <see cref="WalkState.Link"/>, so the script can use the gate or ladder and
    /// walk on.
    ///
    /// Pure logic: everything that touches the client goes through a <see cref="WalkClient"/>, which
    /// the interpreter implements on the real client and the tests on a simulated one.
    /// <see cref="OnLog"/>, when set, gets a line for every decision (path set log), with the
    /// milliseconds since the walk started.
    /// </summary>
    public sealed class PathWalker
    {
        /// <summary>Positions the client's own search expands per try.</summary>
        public const int CLIENT_SEARCH_POPS = 500;

        /// <summary>It arrives within this many units of the goal's height.</summary>
        public const int CLIENT_SEARCH_ZACC = 8;

        /// <summary>Its hard limit, whatever it is asked for.</summary>
        public const int CLIENT_SEARCH_CAP = 5000;

        /// <summary>Back on the tile it left within this: put back by the server.</summary>
        public const int PUT_BACK_MS = 1500;

        /// <summary>The client check asks about this far round a tile it refused (11x11).</summary>
        public const int PROBE_RADIUS = 5;

        private readonly PathPlanner planner;
        private readonly LiveOverlay overlay;
        private WalkClient client;

        private WalkState state;

        // the route
        private PathStep[] steps = Array.Empty<PathStep>();
        private int index = -1;                  // the step the character was last seen on, -1 = start
        private bool onRoute;                    // it is on the route now
        private int startX;                      // where the route starts
        private int startY;
        private int startZ;

        // the goal
        private int goalX;
        private int goalY;
        private int goalZ;
        private bool hasGoalZ;
        private int accuracy;
        private int facet;

        // the character
        private int x;
        private int y;
        private int z;
        private int dir;
        private long now;
        private long lastMove;
        private long lastRefresh;
        private int replansHere;                 // replans since the character last moved
        private int bestLeft;                    // the fewest steps left to the goal so far
        private long bestAt;                     // when that was
        private int bounceX;                     // the tile the character was last put back off, and how often
        private int bounceY;
        private int bounces;
        private int prevX;                       // the tile the character stood on before this one, and
        private int prevY;                       //   since when it stands on this one
        private long arrived;
        private bool clientMode;                 // client mode for this walk

        // client mode
        private int waypoint = -1;               // the waypoint sent, -1 = none
        private long waypointSent;
        private bool waypointMoved;              // the character has moved since
        private int waypointFrom;                // the step it was on when the waypoint was sent
        private int preSent = -1;                // the waypoint the next one was already sent ahead of
        private int lead;                        // how many steps along the route a waypoint may be
        private int stepsTo = -1;                // walk in steps up to this step (after refusals)

        // steps mode
        private int stepIndex = -1;              // the step sent, -1 = none
        private int stepDir;
        private long stepFirst;                  // when it was sent first
        private long nextStep;                   // no new step before this
        private long stepSent;                   // when it was sent last
        private int stepFacing;                  // where the character faced when it was sent
        private int stepFromX;
        private int stepFromY;

        // a door, a link
        private int doorIndex = -1;
        private int doorPhase;                   // 0 face it, 1 open it, 2 see whether it opened
        private int doorTries;
        private long doorSent;
        private int linkIndex = -1;
        private long linkSince;
        private long started;
        private bool checkNow;                   // ask the client about the route ahead on the next tick
        private bool mounted;                    // the character rode at the last refresh

        public PathWalker(PathPlanner planner, LiveOverlay overlay)
        {
            this.planner = planner;
            this.overlay = overlay;
            ResetOptions();
            Reset();
        }

        // Options.

        public WalkMode Mode;

        /// <summary>Waypoints within this many tiles of the character.</summary>
        public int MaxDist;

        /// <summary>A step that hasn't moved the character by then was refused.</summary>
        public uint StepWaitMs;

        /// <summary>Steps go out at least this far apart.</summary>
        public uint StepGapMs;

        /// <summary>The same when the character rides.</summary>
        public uint MountGapMs;

        /// <summary>A step that hasn't moved the character is sent again after this.</summary>
        public uint ResendMs;

        /// <summary>The client must start walking toward a waypoint by then.</summary>
        public uint StartWaitMs;

        /// <summary>The character stood still this long: the client's walk has ended.</summary>
        public uint StopWaitMs;

        /// <summary>A fresh waypoint after this many steps walked.</summary>
        public int KeepAliveSteps;

        /// <summary>The client's walk ended this close to the waypoint: steps the rest.</summary>
        public int EndSteps;

        public uint TurnWaitMs;
        public uint DoorWaitMs;
        public uint LinkWaitMs;

        /// <summary>How often the overlay is read again.</summary>
        public uint RefreshMs;

        /// <summary>How long a learned block lasts.</summary>
        public uint BlockLifeMs;

        /// <summary>No movement for this long: the walk fails.</summary>
        public uint StallMs;

        /// <summary>No closer to the goal for this long: the walk fails.</summary>
        public uint ProgressMs;

        /// <summary>Steps checked against the overlay after each refresh.</summary>
        public int CheckAhead;

        /// <summary>The client is asked about the steps this many tiles ahead, 0 = never.</summary>
        public int CheckDist;

        /// <summary>Run's pause between two ticks.</summary>
        public uint TickMs;

        // Results.

        /// <summary>Of the last search.</summary>
        public PathResult PlanResult;

        /// <summary>Of this walk.</summary>
        public int Replans;

        public WalkLog OnLog;

        /// <summary>How the walk ended, or that it is still going.</summary>
        public WalkState State
        {
            get { return state; }
        }

        /// <summary>The route being walked.</summary>
        public PathStep[] Steps
        {
            get { return steps; }
        }

        /// <summary>The step the character was last seen on, -1 = the start.</summary>
        public int Index
        {
            get { return index; }
        }

        public int Lead
        {
            get { return lead; }
        }

        /// <summary>The waypoint sent, -1 = none.</summary>
        public int Waypoint
        {
            get { return waypoint; }
        }

        public bool ClientMode
        {
            get { return clientMode; }
        }

        public void ResetOptions()
        {
            Mode = WalkMode.Auto;
            MaxDist = 18;
            StepWaitMs = 1500;
            StepGapMs = 200;   // the beta moved the character about 220 ms after each step
            MountGapMs = 100;  // client.exe moved a mounted, running character 95-125 ms after each step
            ResendMs = 500;
            StartWaitMs = 1000;
            StopWaitMs = 500;
            KeepAliveSteps = 3;
            EndSteps = 4;
            TurnWaitMs = 300;
            DoorWaitMs = 800;
            LinkWaitMs = 3000;
            RefreshMs = 1000;
            BlockLifeMs = 60000;
            StallMs = 15000;
            ProgressMs = 30000;
            CheckAhead = 16;
            CheckDist = 12;    // well inside what both clients had loaded at rest (18 to 31 tiles)
            TickMs = 50;
        }

        public void Reset()
        {
            state = WalkState.Idle;
            steps = Array.Empty<PathStep>();
            index = -1;
            onRoute = false;
            Replans = 0;
            ResetActions();
        }

        public void Stop()
        {
            if (state == WalkState.Walking)
            {
                state = WalkState.Stopped;
            }
        }

        /// <summary>
        /// Starts a walk to (gx, gy) and gz when <paramref name="goalHasZ"/>, arriving within
        /// <paramref name="accuracy"/> tiles: on the planner's last route when
        /// <paramref name="usePlan"/> and it was made on the character's facet, else on a new plan
        /// from the character. False when there is no route (<see cref="PlanResult"/> says why) or
        /// no client; <see cref="State"/> says which.
        /// </summary>
        public bool Start(
            WalkClient client, int gx, int gy, int gz, bool goalHasZ, int accuracy, bool usePlan)
        {
            this.client = client;
            Reset();
            goalX = gx;
            goalY = gy;
            goalZ = gz;
            hasGoalZ = goalHasZ;
            this.accuracy = Math.Max(0, accuracy);
            PlanResult = PathResult.Ok;

            int facetOfCharacter;
            if (!client.Position(out x, out y, out z, out dir, out facetOfCharacter))
            {
                state = WalkState.NoClient;
                return false;
            }

            facet = facetOfCharacter;
            now = client.Now();
            started = now;
            lastMove = now;
            replansHere = 0;
            clientMode = Mode == WalkMode.Client && client.CanPathFind();
            lead = 2 * MaxDist;
            nextStep = 0;
            overlay.Expire(now);
            overlay.Unlearn(facetOfCharacter, x, y);
            bestLeft = int.MaxValue;
            bestAt = now;
            bounces = 0;
            prevX = -1;
            prevY = -1;
            arrived = now;
            mounted = false;
            Refresh();

            if (usePlan && planner.StepCount > 0 && planner.StartFacet == facetOfCharacter)
            {
                steps = Copy(planner.Steps, planner.StepCount);
                startX = planner.StartX;
                startY = planner.StartY;
                startZ = planner.StartZ;
                index = -1;
                Locate(steps.Length + 1);   // anywhere on it
                if (!onRoute)
                {
                    index = -1;
                }

                checkNow = true;
            }
            else if (!PlanFull())
            {
                state = PlanResult == PathResult.Stopped ? WalkState.Stopped : WalkState.Blocked;
                return false;
            }

            Log(
                "start at {0},{1},{2} to {3},{4} (acc {5}), {6} mode, {7} live objects, " +
                "route of {8} steps, on step {9}",
                x, y, z, goalX, goalY, this.accuracy, clientMode ? "client" : "steps",
                overlay.ObjectCount, steps.Length, index + 1);

            state = WalkState.Walking;
            return true;
        }

        /// <summary>One round: looks where the character is and sends what comes next. Never waits.</summary>
        public WalkState Tick(WalkClient client)
        {
            WalkState result = state;
            if (state != WalkState.Walking)
            {
                return result;
            }

            this.client = client;
            now = client.Now();

            int nx;
            int ny;
            int nz;
            int ndir;
            int nfacet;
            if (!client.Position(out nx, out ny, out nz, out ndir, out nfacet))
            {
                return Finish(WalkState.NoClient);
            }

            if (nfacet != facet)
            {
                return Finish(WalkState.Failed);   // a gate to another facet: not followed yet
            }

            bool moved = nx != x || ny != y || nz != z;
            int oldX = x;
            int oldY = y;
            if (moved)
            {
                lastMove = now;
                waypointMoved = true;
                replansHere = 0;
            }

            x = nx;
            y = ny;
            z = nz;
            dir = ndir;

            if (moved)
            {
                Locate(2 * MaxDist + 4);
                if (onRoute)
                {
                    Log("at {0},{1},{2}: step {3}", x, y, z, index + 1);
                }
                else
                {
                    Log("at {0},{1},{2}: off the route (last on step {3})", x, y, z, index + 1);
                }

                // Back on the tile it just left: the server refused the step the client had
                // already shown. Twice off the same tile, and it is a learned block.
                bool putBack = x == prevX && y == prevY && now - arrived < PUT_BACK_MS;
                if (putBack)
                {
                    if (oldX == bounceX && oldY == bounceY)
                    {
                        bounces++;
                    }
                    else
                    {
                        bounceX = oldX;
                        bounceY = oldY;
                        bounces = 1;
                    }

                    Log("put back off {0},{1} ({2})", bounceX, bounceY, bounces);
                    if (bounces >= 2)
                    {
                        bounces = 0;
                        if (overlay.IsLearned(facet, bounceX, bounceY))
                        {
                            // Learned already, and the client walked onto it anyway: steps from here.
                            waypoint = -1;
                            stepsTo = Math.Min(steps.Length - 1, index + MaxDist);
                            Log("put back off a learned tile: steps up to step {0}", stepsTo + 1);
                        }
                        else
                        {
                            Log("learned {0},{1}", bounceX, bounceY);
                            overlay.Learn(facet, bounceX, bounceY, now, BlockLifeMs);
                            if (!Replan(index + 1))
                            {
                                return state;
                            }
                        }
                    }
                }

                if (putBack)
                {
                    prevX = -1;                       // so the client's next try onto that tile isn't
                    prevY = -1;                       // taken for a put back off this one
                }
                else
                {
                    prevX = oldX;
                    prevY = oldY;
                }

                arrived = now;
            }

            overlay.Expire(now);
            overlay.Unlearn(facet, x, y);

            if (AtGoal())
            {
                return Finish(WalkState.Arrived);
            }

            if (now - lastMove >= StallMs)
            {
                return Finish(WalkState.Failed);
            }

            Locate(2 * MaxDist + 4);
            if (onRoute && steps.Length - 1 - index < bestLeft)
            {
                bestLeft = steps.Length - 1 - index;
                bestAt = now;
            }
            else if (now - bestAt >= ProgressMs)
            {
                Log("no closer to the goal for {0} s", ProgressMs / 1000);
                return Finish(WalkState.Failed);
            }

            if (now - lastRefresh >= RefreshMs)
            {
                Refresh();
                int blocked = FirstBlockedAhead();
                if (blocked >= 0)
                {
                    Log(
                        "step {0} ({1},{2}) now blocked: {3} live objects",
                        blocked + 1, steps[blocked].X, steps[blocked].Y, overlay.ObjectCount);
                    if (!Replan(blocked))
                    {
                        return state;
                    }
                }
                else
                {
                    checkNow = true;
                }
            }

            if (checkNow)
            {
                int refused = ClientCheck();
                if (refused >= 0 && !Replan(refused))
                {
                    return state;
                }
            }

            if (stepIndex >= 0)
            {
                StepTick();
            }
            else if (doorIndex >= 0)
            {
                DoorTick();
            }
            else if (linkIndex >= 0)
            {
                LinkTick();
            }
            else if (clientMode)
            {
                ClientTick();
            }
            else
            {
                StepTick();
            }

            return state;
        }

        /// <summary>
        /// Ticks until the walk ends, <paramref name="timeoutMs"/> (0 = none) runs out, or the
        /// script is stopped.
        /// </summary>
        public WalkState Run(WalkClient client, uint timeoutMs)
        {
            long began = client.Now();
            while (Tick(client) == WalkState.Walking)
            {
                if (timeoutMs > 0 && client.Now() - began >= timeoutMs)
                {
                    return Finish(WalkState.Timeout);
                }

                if (!client.Wait(TickMs))
                {
                    return Finish(WalkState.Stopped);
                }
            }

            return state;
        }

        /// <summary>The word <c>#PathState</c> shows for a walk state.</summary>
        public static string StateName(WalkState state)
        {
            switch (state)
            {
                case WalkState.Walking:
                    return "walking";

                case WalkState.Arrived:
                    return "arrived";

                case WalkState.Blocked:
                    return "blocked";

                case WalkState.Failed:
                    return "failed";

                case WalkState.Timeout:
                    return "timeout";

                case WalkState.Stopped:
                    return "stopped";

                case WalkState.Link:
                    return "link";

                case WalkState.NoClient:
                    return "noclient";

                default:
                    return "N/A";
            }
        }

        /// <summary>The direction from (x, y) to the neighbouring cell (tx, ty), -1 when it isn't one.</summary>
        public static int DirTo(int x, int y, int tx, int ty)
        {
            for (int d = 0; d <= 7; d++)
            {
                if (x + WalkRules.DirX[d] == tx && y + WalkRules.DirY[d] == ty)
                {
                    return d;
                }
            }

            return -1;
        }

        /// <summary>
        /// The farthest step after <paramref name="from"/> that a waypoint may be: at most
        /// <paramref name="lead"/> steps along <paramref name="steps"/>, every step up to it
        /// within <paramref name="maxDist"/> tiles of (cx, cy), and before any link step or door
        /// cell (<paramref name="doors"/>, when not null, says where the doors are). From when even
        /// the next step doesn't qualify.
        /// </summary>
        public static int WaypointCandidate(
            PathStep[] steps, int from, int cx, int cy, int lead, int maxDist, LiveOverlay doors)
        {
            int result = from;
            int last = Math.Min(steps.Length - 1, from + lead);

            for (int j = from + 1; j <= last; j++)
            {
                if (steps[j].Dir == PathPlanner.DIR_LINK)
                {
                    return result;
                }

                if (Cheb(steps[j].X, steps[j].Y, cx, cy) > maxDist)
                {
                    return result;
                }

                if (doors != null && doors.DoorAt(steps[j].X, steps[j].Y))
                {
                    return result;
                }

                result = j;
            }

            return result;
        }

        /// <summary>
        /// The client's own pathfinder on <paramref name="source"/>, from (sx, sy, sz) to within
        /// <paramref name="acc"/> tiles of (tx, ty) and 8 units of tz, expanding at most
        /// <paramref name="maxPops"/> positions (and never more than the client's 5000).
        /// </summary>
        public static bool ClientSearch(
            WalkSource source, int sx, int sy, int sz,
            int tx, int ty, int tz, int maxPops, int acc)
        {
            PathStep[] ignored;
            return RunClientSearch(source, sx, sy, sz, tx, ty, tz, maxPops, acc, false, out ignored);
        }

        /// <summary>As above, with the steps it found when it found them.</summary>
        public static bool ClientSearch(
            WalkSource source, int sx, int sy, int sz,
            int tx, int ty, int tz, int maxPops, int acc, out PathStep[] path)
        {
            return RunClientSearch(source, sx, sy, sz, tx, ty, tz, maxPops, acc, true, out path);
        }

        private static bool RunClientSearch(
            WalkSource source, int sx, int sy, int sz,
            int tx, int ty, int tz, int maxPops, int acc, bool wantPath, out PathStep[] path)
        {
            ClientSearchRun run = new ClientSearchRun(source, tx, ty, tz, maxPops, acc, wantPath);
            return run.Execute(sx, sy, sz, out path);
        }

        private static int Cheb(int x, int y, int x2, int y2)
        {
            return Math.Max(Math.Abs(x - x2), Math.Abs(y - y2));
        }

        private static PathStep[] Copy(PathStep[] source, int count)
        {
            PathStep[] result = new PathStep[count];
            Array.Copy(source, result, Math.Min(count, source.Length));
            return result;
        }

        private void Log(string format, params object[] args)
        {
            if (OnLog != null)
            {
                string when = (now - started).ToString(CultureInfo.InvariantCulture);
                OnLog(when.PadLeft(6) + "  " + string.Format(CultureInfo.InvariantCulture, format, args));
            }
        }

        private WalkState Finish(WalkState newState)
        {
            if (newState != state && newState != WalkState.Walking)
            {
                Log("end: {0} at {1},{2},{3}", StateName(newState), x, y, z);
            }

            state = newState;
            return newState;
        }

        /// <summary>The least time between two walk-macro steps: shorter when the character rides.</summary>
        private uint StepGap()
        {
            return mounted ? MountGapMs : StepGapMs;
        }

        private void ResetActions()
        {
            waypoint = -1;
            preSent = -1;
            stepsTo = -1;
            stepIndex = -1;
            doorIndex = -1;
            linkIndex = -1;
        }

        private void StepPos(int i, out int px, out int py, out int pz)
        {
            if (i < 0)
            {
                px = startX;
                py = startY;
                pz = startZ;
            }
            else
            {
                px = steps[i].X;
                py = steps[i].Y;
                pz = steps[i].Z;
            }
        }

        private bool AtGoal()
        {
            bool result = Math.Abs(x - goalX) <= accuracy
                && Math.Abs(y - goalY) <= accuracy
                && (!hasGoalZ || Math.Abs(z - goalZ) <= planner.AccuracyZ);
            if (result)
            {
                return true;
            }

            // The route's end is the goal, or next to it when nothing stands on the goal; a route
            // of no steps ends where it starts.
            int tx;
            int ty;
            int tz;
            StepPos(steps.Length - 1, out tx, out ty, out tz);
            return x == tx && y == ty && Math.Abs(z - tz) <= CLIENT_SEARCH_ZACC;
        }

        /// <summary>Where on the route is the character? Looks <paramref name="window"/> steps either side of the last place.</summary>
        private void Locate(int window)
        {
            onRoute = false;

            int first = Math.Max(-1, index - window);
            int last = Math.Min(steps.Length - 1, index + window);

            for (int i = first; i <= last; i++)
            {
                int px;
                int py;
                int pz;
                StepPos(i, out px, out py, out pz);

                if (px == x && py == y && Math.Abs(pz - z) <= CLIENT_SEARCH_ZACC)
                {
                    index = i;
                    onRoute = true;
                    return;
                }
            }
        }

        private void Refresh()
        {
            LiveObj[] objects;
            client.LiveObjects(x, y, out objects);
            overlay.SetObjects(objects);
            lastRefresh = now;

            bool rode = client.Mounted();
            if (rode != mounted)
            {
                mounted = rode;
                if (rode)
                {
                    Log("mounted: steps {0} ms apart at least", MountGapMs);
                }
                else
                {
                    Log("on foot: steps {0} ms apart at least", StepGapMs);
                }
            }
        }

        /// <summary>The first of the next CheckAhead steps the overlay no longer allows, -1 = none.</summary>
        private int FirstBlockedAhead()
        {
            int px;
            int py;
            int pz;
            StepPos(index, out px, out py, out pz);

            int last = Math.Min(steps.Length - 1, index + CheckAhead);
            for (int i = index + 1; i <= last; i++)
            {
                int newZ;
                if (steps[i].Dir != PathPlanner.DIR_LINK
                    && !WalkRules.CanStep(overlay, px, py, pz, steps[i].Dir, out newZ))
                {
                    return i;
                }

                px = steps[i].X;
                py = steps[i].Y;
                pz = steps[i].Z;
            }

            return -1;
        }

        /// <summary>
        /// The client's step check for checks[1..], checks[0] being filled here with the step onto
        /// the character's own tile (north, from its height), which the client must allow. When it
        /// doesn't, the client hasn't loaded the area or answers nothing sensible, and the answer
        /// is dropped.
        /// </summary>
        private bool AskClient(StepCheck[] checks, string what)
        {
            checks[0].X = x;
            checks[0].Y = y;
            checks[0].Z = z;
            checks[0].Dir = 0;

            bool result = client.CheckSteps(checks);
            if (!result)
            {
                Log("client check ({0}, {1} tiles): no answer", what, checks.Length - 1);
            }
            else if (checks[0].NewZ == -128)
            {
                Log("client check ({0}): the character's own tile refused, answer dropped", what);
                result = false;
            }

            return result;
        }

        /// <summary>
        /// A tile the client refused becomes a learned block, unless a door the walker opens or a
        /// mobile stands on it: the overlay has those already.
        /// </summary>
        private bool LearnRefusal(StepCheck check)
        {
            bool result = false;

            if (overlay.OpenDoors && overlay.DoorAt(check.X, check.Y))
            {
                Log("client check: {0},{1} refused, a door to open", check.X, check.Y);
            }
            else if (overlay.MobileAt(check.X, check.Y))
            {
                Log("client check: {0},{1} refused, a mobile there", check.X, check.Y);
            }
            else
            {
                overlay.Learn(facet, check.X, check.Y, now, BlockLifeMs);
                result = true;
            }

            return result;
        }

        /// <summary>
        /// The cells round a tile the client refused, <see cref="PROBE_RADIUS"/> each way and
        /// within <see cref="CheckDist"/> of the character, that our own model lets the character
        /// step onto from the south at the height nearest z: the client is asked about the same
        /// steps, and each it refuses is learned as well. So a house our model lacks is learned in
        /// one go, rather than a row of it per replan.
        /// </summary>
        private void Probe(int cx, int cy, int z0)
        {
            StepCheck[] checks = new StepCheck[WalkRules.STEP_CHECK_MAX];
            int n = 1;                                        // checks[0] is AskClient's

            for (int py = cy - PROBE_RADIUS; py <= cy + PROBE_RADIUS; py++)
            {
                for (int px = cx - PROBE_RADIUS; px <= cx + PROBE_RADIUS; px++)
                {
                    if (n >= WalkRules.STEP_CHECK_MAX)
                    {
                        break;
                    }

                    if ((px == x && py == y) || Cheb(x, y, px, py) > CheckDist)
                    {
                        continue;
                    }

                    if (overlay.IsLearned(facet, px, py))
                    {
                        continue;
                    }

                    int sz = z0;
                    int newZ;
                    if (!WalkRules.StandZ(overlay, px, py + 1, ref sz)
                        || !WalkRules.CanStep(overlay, px, py + 1, sz, 0, out newZ))
                    {
                        continue;
                    }

                    checks[n].X = px;
                    checks[n].Y = py;
                    checks[n].Z = sz;
                    checks[n].Dir = 0;
                    n++;
                }
            }

            if (n == 1)
            {
                return;
            }

            Array.Resize(ref checks, n);
            if (!AskClient(checks, "area"))
            {
                return;
            }

            int refusals = 0;
            for (int k = 1; k < n; k++)
            {
                if (checks[k].NewZ == -128 && LearnRefusal(checks[k]))
                {
                    refusals++;
                }
            }

            Log(
                "client check round {0},{1}: {2} of {3} tiles refused, learned",
                cx, cy, refusals, n - 1);
        }

        /// <summary>
        /// Asks the client about the route ahead: every step within <see cref="CheckDist"/> tiles
        /// of the character, up to a link, from the height of the step before, and a diagonal's two
        /// flanks as well, as the client's own pathfinder checks them. Returns the first step with a
        /// tile the client refused (now learned, and the area round it probed), -1 when none. A
        /// step the client lands more than 2 away from the plan's height takes the client's, and the
        /// rest is asked again on the next tick, from there.
        /// </summary>
        private int ClientCheck()
        {
            int result = -1;
            checkNow = false;
            if (CheckDist <= 0)
            {
                return result;
            }

            StepCheck[] checks = new StepCheck[WalkRules.STEP_CHECK_MAX];
            int[] owner = new int[WalkRules.STEP_CHECK_MAX];   // the step each entry belongs to
            int n = 0;

            void Add(int ax, int ay, int az, int adir, int aowner)
            {
                checks[n].X = ax;
                checks[n].Y = ay;
                checks[n].Z = az;
                checks[n].Dir = adir;
                checks[n].NewZ = -128;
                owner[n] = aowner;
                n++;
            }

            Add(0, 0, 0, 0, -1);                               // AskClient's own-tile entry

            int px;
            int py;
            int pz;
            StepPos(index, out px, out py, out pz);

            int i = index + 1;
            while (i <= steps.Length - 1 && n + 3 <= WalkRules.STEP_CHECK_MAX)
            {
                if (steps[i].Dir == PathPlanner.DIR_LINK)
                {
                    break;
                }

                if (Cheb(x, y, steps[i].X, steps[i].Y) > CheckDist)
                {
                    break;
                }

                int d = DirTo(px, py, steps[i].X, steps[i].Y);
                if (d < 0)
                {
                    break;
                }

                Add(steps[i].X, steps[i].Y, pz, d, i);
                if ((d & 1) != 0)
                {
                    int t = (d + 1) & 7;
                    Add(px + WalkRules.DirX[t], py + WalkRules.DirY[t], pz, t, i);
                    t = (d + 7) & 7;
                    Add(px + WalkRules.DirX[t], py + WalkRules.DirY[t], pz, t, i);
                }

                px = steps[i].X;
                py = steps[i].Y;
                pz = steps[i].Z;
                i++;
            }

            if (n == 1)
            {
                return result;
            }

            Array.Resize(ref checks, n);
            if (!AskClient(checks, "route"))
            {
                return result;
            }

            int k = 1;
            while (k < n)
            {
                i = owner[k];
                int first = -1;
                int j = k;

                while (j < n && owner[j] == i)                 // the step's own tile, then its flanks
                {
                    if (checks[j].NewZ == -128 && LearnRefusal(checks[j]))
                    {
                        Log("client check: step {0} refused at {1},{2}: learned", i + 1, checks[j].X, checks[j].Y);
                        if (first < 0)
                        {
                            first = j;
                        }
                    }

                    j++;
                }

                if (first >= 0)
                {
                    Probe(checks[first].X, checks[first].Y, checks[first].Z);
                    return i;
                }

                if (checks[k].NewZ != -128 && Math.Abs(checks[k].NewZ - steps[i].Z) > 2)
                {
                    Log(
                        "client check: step {0} ({1},{2}) lands at {3}, planned {4}",
                        i + 1, steps[i].X, steps[i].Y, checks[k].NewZ, steps[i].Z);
                    steps[i].Z = checks[k].NewZ;
                    checkNow = true;
                    return i;
                }

                k = j;
            }

            return result;
        }

        /// <summary>The planner's route becomes the walk's, from where the character is.</summary>
        private void TakePlan()
        {
            steps = Copy(planner.Steps, planner.StepCount);
            startX = x;
            startY = y;
            startZ = z;
            index = -1;
            onRoute = true;
            checkNow = true;
        }

        private bool PlanFull()
        {
            int oldAccuracy = planner.AccuracyXY;
            planner.AccuracyXY = accuracy;
            client.Busy(true);
            try
            {
                // Planned without the facing, as path find is: else a first step the way the
                // character faces saves a turn, and an equally long V wins over a straight line.
                PlanResult = planner.Find(
                    overlay, facet, x, y, z, -1, goalX, goalY, goalZ, hasGoalZ, client.StopFlag());
            }
            finally
            {
                client.Busy(false);
                planner.AccuracyXY = oldAccuracy;
            }

            bool result = PlanResult == PathResult.Ok;
            if (result)
            {
                TakePlan();
            }

            Log(
                "full plan from {0},{1},{2}: {3}, {4} steps",
                x, y, z, PathPlanner.ResultName(PlanResult), planner.StepCount);
            return result;
        }

        /// <summary>A short search from the character back to step r of the route, spliced in front of the rest.</summary>
        private bool PlanLocal(int r, out bool stopped)
        {
            bool result = false;
            stopped = false;
            if (r <= index || r >= steps.Length - 1)
            {
                return false;   // rejoining at the end is a full plan
            }

            int oldAccuracy = planner.AccuracyXY;
            int oldAccuracyZ = planner.AccuracyZ;
            int oldMargin = planner.Margin;
            int oldMaxNodes = planner.MaxNodes;
            planner.AccuracyXY = 0;
            planner.AccuracyZ = 2;
            planner.Margin = 2 * MaxDist;
            planner.MaxNodes = 30000;

            PathResult planResult;
            client.Busy(true);
            try
            {
                planResult = planner.Find(
                    overlay, facet, x, y, z, -1, steps[r].X, steps[r].Y, steps[r].Z, true,
                    client.StopFlag());
            }
            finally
            {
                client.Busy(false);
                planner.AccuracyXY = oldAccuracy;
                planner.AccuracyZ = oldAccuracyZ;
                planner.Margin = oldMargin;
                planner.MaxNodes = oldMaxNodes;
            }

            stopped = planResult == PathResult.Stopped;
            if (planResult != PathResult.Ok || planner.GoalNear)
            {
                Log("short plan back to step {0}: {1}", r + 1, PathPlanner.ResultName(planResult));
                return false;
            }

            Log("short plan back to step {0}: {1} steps", r + 1, planner.StepCount);

            PathStep[] spliced = new PathStep[planner.StepCount + steps.Length - 1 - r];
            for (int i = 0; i < planner.StepCount; i++)
            {
                spliced[i] = planner.Steps[i];
            }

            for (int i = r + 1; i < steps.Length; i++)
            {
                spliced[planner.StepCount + i - r - 1] = steps[i];
            }

            planner.Steps = spliced;              // path get shows the route being walked
            planner.StepCount = spliced.Length;
            TakePlan();
            result = true;

            return result;
        }

        private bool Replan(int blocked)
        {
            ResetActions();
            Replans++;
            replansHere++;
            if (replansHere > 8)
            {
                Finish(WalkState.Failed);
                return false;
            }

            if (blocked <= index)
            {
                blocked = index + 1;
            }

            Log("replan at {0},{1},{2}, trouble at step {3}", x, y, z, blocked + 1);

            bool stopped;
            if (PlanLocal(blocked + 12, out stopped))
            {
                return true;
            }

            if (!stopped)
            {
                if (PlanFull())
                {
                    return true;
                }

                stopped = PlanResult == PathResult.Stopped;
            }

            if (stopped)
            {
                Finish(WalkState.Stopped);
            }
            else
            {
                Finish(WalkState.Blocked);
            }

            return false;
        }

        /// <summary>
        /// Would the client walk from (x, y, z) to step j, by a way that doesn't cross a learned
        /// block? The client doesn't know those blocks, so its search is run without them: a
        /// learned tile on its way means it would walk into the very thing the walker learned to go
        /// round.
        /// </summary>
        private bool ClientTakes(int px, int py, int pz, int j)
        {
            PathStep[] path;
            bool result;
            overlay.IgnoreLearned = true;
            try
            {
                result = ClientSearch(
                    overlay, px, py, pz, steps[j].X, steps[j].Y, steps[j].Z,
                    CLIENT_SEARCH_POPS, 0, out path);
            }
            finally
            {
                overlay.IgnoreLearned = false;
            }

            if (result && overlay.LearnedCount > 0)
            {
                for (int i = 0; i < path.Length; i++)
                {
                    if (overlay.IsLearned(facet, path[i].X, path[i].Y))
                    {
                        return false;
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Sends the client to the farthest waypoint after <paramref name="from"/> it should accept.
        /// Moving: the character is still walking toward <paramref name="from"/>, which the client
        /// then plans from.
        /// </summary>
        private bool SendWaypoint(int from, bool moving)
        {
            LiveOverlay doors = overlay.OpenDoors ? overlay : null;
            int j = WaypointCandidate(steps, from, x, y, lead, MaxDist, doors);
            int candidate = j;

            int px;
            int py;
            int pz;
            StepPos(from, out px, out py, out pz);
            while (j > from && !ClientTakes(px, py, pz, j))
            {
                j = from + (j - from) * 3 / 4;
            }

            if (j <= from)
            {
                Log(
                    "no waypoint after step {0} (farthest allowed: step {1}, lead {2})",
                    from + 1, candidate + 1, lead);
                return false;
            }

            Log(
                "waypoint step {0} = {1},{2},{3} (farthest allowed: step {4}, lead {5}){6}",
                j + 1, steps[j].X, steps[j].Y, steps[j].Z, candidate + 1, lead,
                moving ? ", sent ahead" : "");

            client.MarkJournal();
            client.PathFind(steps[j].X, steps[j].Y, steps[j].Z);
            waypoint = j;
            waypointFrom = index;
            waypointSent = now;
            waypointMoved = moving;
            return true;
        }

        /// <summary>
        /// The client refused a waypoint: the next one comes nearer, and after a few, a stretch in
        /// steps.
        /// </summary>
        private void Refused(string why, bool toSteps)
        {
            waypoint = -1;
            if (!toSteps)
            {
                lead = lead / 2;
            }

            if (toSteps || lead < 3)
            {
                stepsTo = Math.Min(steps.Length - 1, index + MaxDist);
                if (lead < 3)
                {
                    lead = MaxDist;
                }

                Log("refused ({0}): steps up to step {1}", why, stepsTo + 1);
            }
            else
            {
                Log("refused ({0}): lead {1}", why, lead);
            }
        }

        private void SendStep(int n)
        {
            int d = DirTo(x, y, steps[n].X, steps[n].Y);
            if (d < 0)
            {
                Replan(n);
                return;
            }

            if (now < nextStep)
            {
                return;   // the client takes one step at a time
            }

            nextStep = now + StepGap();
            Log("step {0}: dir {1} to {2},{3}", n + 1, d, steps[n].X, steps[n].Y);
            client.Step(d);
            stepIndex = n;
            stepDir = d;
            stepFacing = dir;
            stepFirst = now;
            stepSent = now;
            stepFromX = x;
            stepFromY = y;
        }

        /// <summary>Nothing under way: what comes next on the route.</summary>
        private void NextAction()
        {
            if (!onRoute)
            {
                Replan(index + 1);
                return;
            }

            int n = index + 1;
            if (n > steps.Length - 1)
            {
                return;
            }

            if (steps[n].Dir == PathPlanner.DIR_LINK)
            {
                LinkTick();
            }
            else if (overlay.OpenDoors && overlay.DoorAt(steps[n].X, steps[n].Y))
            {
                DoorTick();
            }
            else if (!clientMode || index < stepsTo || !SendWaypoint(index, false))
            {
                SendStep(n);
            }
        }

        private void ClientTick()
        {
            if (waypoint >= 0)
            {
                if (onRoute && index >= waypoint)
                {
                    Log("reached waypoint step {0}", waypoint + 1);
                    waypoint = -1;                       // there: the lead grows back
                    if (lead < 2 * MaxDist)
                    {
                        lead = Math.Min(2 * MaxDist, lead + 4);
                    }
                }
                else if (client.CantGetThere())
                {
                    Refused("\"can't get there\"", false);
                    return;
                }
                else if (!waypointMoved)
                {
                    if (now - waypointSent >= StartWaitMs)
                    {
                        Refused("it didn't start", true);
                    }

                    return;
                }
                else if (now - lastMove >= StopWaitMs)
                {
                    int w = waypoint;                    // it walked, and stopped short
                    waypoint = -1;
                    if (onRoute && w - index <= EndSteps)
                    {
                        // Nearly there: the rest with the walk macro. If the waypoint can't be
                        // reached (the client stops next to such a tile, silently), the refused
                        // step makes it a learned block.
                        Log("the client's walk ended {0} steps short: steps to the waypoint", w - index);
                        stepsTo = w;
                        SendStep(index + 1);
                        return;
                    }

                    if (!onRoute)
                    {
                        // Off the route: the client's own way, which here the server kept
                        // correcting. Steps.
                        Log("the client's walk ended off the route");
                        if (Replan(index + 1))
                        {
                            stepsTo = Math.Min(steps.Length - 1, index + MaxDist);
                            Log("steps up to step {0}", stepsTo + 1);
                        }

                        return;
                    }

                    Log("the client's walk ended at step {0}", index + 1);
                }
                else
                {
                    // Still walking. Every few steps, and when nearly there, the next waypoint goes
                    // out now: the client's walk ends after a handful of steps, and so it doesn't
                    // stop at the waypoint.
                    if (onRoute && index - waypointFrom >= KeepAliveSteps && waypoint - index >= 2
                        && waypoint >= stepsTo)
                    {
                        int w = waypoint;
                        if (!SendWaypoint(index, true))
                        {
                            waypoint = w;                // none: the one out stays, and no retry
                            waypointFrom = index;        // until a few more steps
                        }
                    }
                    else if (onRoute && waypoint - index <= 3 && preSent != waypoint
                        && waypoint < steps.Length - 1 && waypoint >= stepsTo
                        && steps[waypoint + 1].Dir != PathPlanner.DIR_LINK
                        && !(overlay.OpenDoors
                            && overlay.DoorAt(steps[waypoint + 1].X, steps[waypoint + 1].Y)))
                    {
                        preSent = waypoint;
                        SendWaypoint(waypoint, true);
                    }

                    return;
                }
            }

            NextAction();
        }

        private void StepTick()
        {
            if (stepIndex >= 0)
            {
                if (x != stepFromX || y != stepFromY)
                {
                    stepIndex = -1;                      // it moved; Locate has placed it
                }
                else if (now - stepFirst >= StepWaitMs)
                {
                    int n = stepIndex;                   // refused
                    stepIndex = -1;
                    Log("step {0} refused: learned {1},{2}", n + 1, steps[n].X, steps[n].Y);
                    overlay.Learn(facet, steps[n].X, steps[n].Y, now, BlockLifeMs);
                    Replan(n);
                    return;
                }
                else
                {
                    // Not taken yet: it only turned the character, or came while a step was under way.
                    if (now - stepSent >= ResendMs
                        || (dir == stepDir && stepFacing != stepDir && now - stepSent >= TurnWaitMs))
                    {
                        Log("step {0} again (facing {1})", stepIndex + 1, dir);
                        stepFacing = dir;
                        client.Step(stepDir);
                        stepSent = now;
                        nextStep = now + StepGap();  // the next one no sooner than after any step
                    }

                    return;
                }
            }

            if (clientMode && index >= stepsTo)
            {
                ClientTick();
            }
            else
            {
                NextAction();
            }
        }

        private void DoorTick()
        {
            int n = index + 1;

            if (doorIndex != n)
            {
                doorIndex = -1;
                if (!onRoute || n > steps.Length - 1
                    || !overlay.DoorAt(steps[n].X, steps[n].Y))
                {
                    return;
                }

                doorIndex = n;
                doorPhase = 0;
                doorTries = 0;
                Log("door at {0},{1} (step {2})", steps[n].X, steps[n].Y, n + 1);
            }

            int d = DirTo(x, y, steps[n].X, steps[n].Y);
            if (d < 0)
            {
                doorIndex = -1;
                Replan(n);
                return;
            }

            switch (doorPhase)
            {
                case 0:   // face it: a step toward a shut door turns
                    doorPhase = 1;
                    doorSent = 0;
                    if (dir != d)
                    {
                        client.Step(d);
                        doorSent = now;
                    }

                    break;

                case 1:
                    if (doorSent == 0 || now - doorSent >= TurnWaitMs)
                    {
                        Log("open door, try {0}", doorTries + 1);
                        client.OpenDoor();
                        doorTries++;
                        doorSent = now;
                        doorPhase = 2;
                    }

                    break;

                case 2:
                    if (now - doorSent >= DoorWaitMs)
                    {
                        Refresh();
                        if (!overlay.DoorAt(steps[n].X, steps[n].Y))
                        {
                            doorIndex = -1;          // open: through it
                            SendStep(n);
                        }
                        else if (doorTries < 2)
                        {
                            doorPhase = 1;
                        }
                        else
                        {
                            doorIndex = -1;
                            Log("door still shut: learned {0},{1}", steps[n].X, steps[n].Y);
                            overlay.Learn(facet, steps[n].X, steps[n].Y, now, BlockLifeMs);
                            Replan(n);
                        }
                    }

                    break;
            }
        }

        private void LinkTick()
        {
            int n = index + 1;

            if (!onRoute || n > steps.Length - 1 || steps[n].Dir != PathPlanner.DIR_LINK)
            {
                linkIndex = -1;                          // it jumped (or left): on as usual
                return;
            }

            if (linkIndex != n)
            {
                linkIndex = n;
                linkSince = now;
                Log("on the start of link step {0}: waiting for the jump", n + 1);
            }

            if (now - linkSince >= LinkWaitMs)
            {
                Finish(WalkState.Link);
            }
        }
    }

    /// <summary>
    /// The client's search, as read from its code and first emulated in the investigation that
    /// found it (docs/pathfinding.md, "The client's own pathfinder"): the open list is kept sorted
    /// by F, a new node going before the first one whose F is not below its own; a node reached
    /// again more cheaply gets its new cost but keeps its place in the list, and a closed one is
    /// not opened again.
    ///
    /// A class of its own because the Pascal's nested procedures share its arrays and counters;
    /// keeping them as fields is the same shape without closures over locals.
    /// </summary>
    internal sealed class ClientSearchRun
    {
        private struct Node
        {
            public int X;
            public int Y;
            public int Z;
            public int G;
            public float H;
            public float F;
            public int Parent;
            public int Next;
        }

        private readonly WalkSource source;
        private readonly int targetX;
        private readonly int targetY;
        private readonly int targetZ;
        private readonly int maxPops;
        private readonly int accuracy;
        private readonly bool wantPath;

        private Node[] nodes;
        private int count;
        private int[] hash;
        private int mask;
        private int openHead;
        private int pops;

        public ClientSearchRun(
            WalkSource source, int tx, int ty, int tz, int maxPops, int accuracy, bool wantPath)
        {
            this.source = source;
            targetX = tx;
            targetY = ty;
            targetZ = tz;
            this.maxPops = maxPops;
            this.accuracy = accuracy;
            this.wantPath = wantPath;
        }

        public bool Execute(int sx, int sy, int sz, out PathStep[] path)
        {
            path = Array.Empty<PathStep>();

            int limit = Math.Min(maxPops, PathWalker.CLIENT_SEARCH_CAP);
            nodes = new Node[(limit + 1) * 8 + 1];

            int size = 64;
            while (size < 2 * nodes.Length)
            {
                size *= 2;
            }

            hash = new int[size];
            for (int i = 0; i < size; i++)
            {
                hash[i] = -1;
            }

            mask = size - 1;

            nodes[0].X = sx;
            nodes[0].Y = sy;
            nodes[0].Z = sz;
            nodes[0].G = 0;
            nodes[0].H = Heur(sx, sy, sz);
            nodes[0].F = nodes[0].H;
            nodes[0].Parent = -1;
            nodes[0].Next = -1;
            hash[HashOf(sx, sy, sz)] = 0;

            count = 1;
            openHead = 0;
            pops = 0;

            while (openHead >= 0)
            {
                int n = openHead;
                openHead = nodes[n].Next;
                pops++;
                if (pops > limit)
                {
                    return false;
                }

                if (Math.Abs(nodes[n].X - targetX) <= accuracy
                    && Math.Abs(nodes[n].Y - targetY) <= accuracy
                    && Math.Abs(nodes[n].Z - targetZ) <= PathWalker.CLIENT_SEARCH_ZACC)
                {
                    if (wantPath)
                    {
                        path = BuildPath(n);
                    }

                    return true;
                }

                for (int d = 0; d <= 7; d++)
                {
                    int newZ;
                    bool ok = CanGo(nodes[n].X, nodes[n].Y, nodes[n].Z, d, out newZ);

                    if (ok && (d & 1) != 0)
                    {
                        int flankZ;
                        ok = CanGo(nodes[n].X, nodes[n].Y, nodes[n].Z, d - 1, out flankZ)
                            && CanGo(nodes[n].X, nodes[n].Y, nodes[n].Z, (d + 1) & 7, out flankZ);
                    }

                    if (ok)
                    {
                        Add(n, nodes[n].X + WalkRules.DirX[d], nodes[n].Y + WalkRules.DirY[d], newZ);
                    }
                }
            }

            return false;
        }

        private float Heur(int x, int y, int z)
        {
            int dx = x - targetX;
            int dy = y - targetY;
            int dz = z - targetZ;
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        private int HashOf(int x, int y, int z)
        {
            uint mixed = (uint)x * 73856093u
                ^ (uint)y * 19349663u
                ^ (uint)(z + 128) * 83492791u;
            return (int)(mixed & (uint)mask);
        }

        private void InsertOpen(int i)
        {
            int previous = -1;
            int current = openHead;

            while (current >= 0 && !(nodes[i].F <= nodes[current].F))
            {
                previous = current;
                current = nodes[current].Next;
            }

            nodes[i].Next = current;
            if (previous < 0)
            {
                openHead = i;
            }
            else
            {
                nodes[previous].Next = i;
            }
        }

        private void Add(int parent, int x, int y, int z)
        {
            int g = nodes[parent].G + 1;
            int h = HashOf(x, y, z);

            while (hash[h] >= 0)
            {
                int i = hash[h];
                if (nodes[i].X == x && nodes[i].Y == y && nodes[i].Z == z)
                {
                    if (nodes[i].G > g)
                    {
                        nodes[i].G = g;
                        nodes[i].F = nodes[i].H + g;
                        nodes[i].Parent = parent;
                    }

                    return;
                }

                h = (h + 1) & mask;
            }

            if (count >= nodes.Length)
            {
                return;
            }

            int node = count;
            count++;
            nodes[node].X = x;
            nodes[node].Y = y;
            nodes[node].Z = z;
            nodes[node].G = g;
            nodes[node].H = Heur(x, y, z);
            nodes[node].F = nodes[node].H + g;
            nodes[node].Parent = parent;
            hash[h] = node;
            InsertOpen(node);
        }

        private bool CanGo(int x, int y, int z, int dir, out int newZ)
        {
            newZ = z;
            return WalkRules.CalculateNewZ(
                source, x + WalkRules.DirX[dir], y + WalkRules.DirY[dir], ref newZ, dir);
        }

        private PathStep[] BuildPath(int goal)
        {
            int n = 0;
            int k = goal;
            while (nodes[k].Parent >= 0)
            {
                n++;
                k = nodes[k].Parent;
            }

            PathStep[] result = new PathStep[n];
            k = goal;
            while (n > 0)
            {
                n--;
                result[n].X = nodes[k].X;
                result[n].Y = nodes[k].Y;
                result[n].Z = nodes[k].Z;
                result[n].Dir = PathWalker.DirTo(
                    nodes[nodes[k].Parent].X, nodes[nodes[k].Parent].Y,
                    nodes[k].X, nodes[k].Y);
                k = nodes[k].Parent;
            }

            return result;
        }
    }
}
