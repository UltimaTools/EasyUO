// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.IO;
using EasyUO.Common.Text;
using EasyUO.Engine.Pathfinding;

namespace EasyUO.Parser.Script
{
    /// <summary>
    /// Port of the PATH command in <c>parser/EuoInterpreter.pas</c>: the script-side options and
    /// rules, the planner calls, and the walker adapter. The pathfinding engine itself
    /// (<c>PathPlanner</c>, <c>PathWalker</c>, <c>LiveOverlay</c>) is already ported in
    /// <c>EasyUO.Engine.Pathfinding</c>; this file is the command surface and the bridge to the
    /// interpreter's client, journal and Delay.
    ///
    /// Every sub-command sets <c>#PathState</c>: <c>ok</c>, a planner result, <c>blocked</c>,
    /// a walker state, <c>noclient</c>, <c>nomap</c>, or <c>error: ...</c> for bad arguments.
    /// PATH is registered without the client gate so rules can be set before a client is attached;
    /// FIND, CAN and the walking sub-commands check for one themselves.
    /// </summary>
    public sealed partial class Interpreter
    {
        private bool pathFromSet;
        private int pathFromX;
        private int pathFromY;
        private int pathFromZ;
        private int pathFromF;

        private bool pathGoalSet;
        private int pathGoalX;
        private int pathGoalY;
        private int pathGoalZ;
        private bool pathGoalHasZ;
        private int pathGoalAcc;

        private string pathLogFile = string.Empty;
        private InterpreterWalkClient pathCli;

        private void PathProc()
        {
            PathPlanner planner = UOCmd.PathPlanner;
            string sub = parList.Count > 1 ? parList[1].StrU : string.Empty;

            if (sub == "FIND")
            {
                PathFindSub();
            }
            else if (sub == "CAN")
            {
                PathCanSub();
            }
            else if (sub == "CHECK")
            {
                PathCheckSub();
            }
            else if (sub == "SET")
            {
                PathSetSub();
            }
            else if (sub == "BLOCK" || sub == "UNBLOCK" || sub == "AVOID")
            {
                PathAreaSub(sub);
            }
            else if (sub == "LINK")
            {
                PathLinkSub();
            }
            else if (sub == "GO")
            {
                PathGoSub();
            }
            else if (sub == "WALK")
            {
                uint timeout = 0;
                if (parList.Count > 2)
                {
                    timeout = unchecked(ParseTicksOrSeconds(parList[2], 0) * 50);
                }

                PathWalkRun(false, false, timeout);
            }
            else if (sub == "STEP")
            {
                PathWalkRun(false, true, 0);
            }
            else if (sub == "STOP")
            {
                UOCmd.PathWalker.Stop();
                pathState = "stopped";
            }
            else if (sub == "GET")
            {
                int step = 0;
                if (parList[2].IntValid)
                {
                    step = (int)parList[2].Int;
                }

                if (step >= 1 && step <= pathCnt && step <= planner.StepCount)
                {
                    PathStep value = planner.Steps[step - 1];
                    pathX = value.X;
                    pathY = value.Y;
                    pathZ = value.Z;
                    pathDir = value.Dir;
                    pathState = "ok";
                }
                else
                {
                    pathX = 0;
                    pathY = 0;
                    pathZ = 0;
                    pathDir = -1;
                    pathState = "error: no step " + parList[2].Str + " (1.." + IntToStr(pathCnt) + ")";
                }
            }
            else if (sub == "FROM")
            {
                if (parList.Count == 2)
                {
                    pathFromSet = false;
                    pathState = "ok";
                }
                else if (parList[2].CardValid
                    && parList[3].CardValid
                    && parList[4].IntValid)
                {
                    pathFromF = PathFacet();
                    if (parList[5].CardValid)
                    {
                        pathFromF = (int)parList[5].Int;
                    }

                    pathFromX = (int)parList[2].Int;
                    pathFromY = (int)parList[3].Int;
                    pathFromZ = (int)parList[4].Int;
                    pathFromSet = true;
                    pathState = "ok";
                }
                else
                {
                    pathState = "error: path from {x} {y} {z} [facet]";
                }
            }
            else if (sub == "CLEAR")
            {
                string what = parList[2].StrU;

                if (what.Length == 0 || what == "ALL")
                {
                    planner.ClearRules(true, true, true);
                    UOCmd.PathLive.ClearLearned();
                }
                else if (what == "BLOCKS" || what == "BLOCK")
                {
                    planner.ClearRules(true, false, false);
                }
                else if (what == "AVOIDS" || what == "AVOID")
                {
                    planner.ClearRules(false, true, false);
                }
                else if (what == "LINKS" || what == "LINK")
                {
                    planner.ClearRules(false, false, true);
                }
                else if (what == "LEARNED")
                {
                    UOCmd.PathLive.ClearLearned();
                }
                else
                {
                    pathState = "error: path clear [blocks|avoid|links|learned|all]";
                    return;
                }

                pathState = "ok";
            }
            else
            {
                pathState = "error: unknown path command: " + parList[1].Str;
            }
        }

        private int PathFacet()
        {
            if (pathFromSet)
            {
                return pathFromF;
            }

            return UOSel.Nr > 0 ? (int)UOVar.CursKind : 0;
        }

        /// <summary>
        /// Where a plan starts: PATH FROM's position, else the character's. False and
        /// <c>#PathState = "noclient"</c> when neither is there.
        /// </summary>
        private bool PathStart(out int x, out int y, out int z, out int dir, out int facet)
        {
            if (pathFromSet)
            {
                x = pathFromX;
                y = pathFromY;
                z = pathFromZ;
                dir = -1;
                facet = pathFromF;
                return true;
            }

            if (UOSel.Nr == 0)
            {
                x = 0;
                y = 0;
                z = 0;
                dir = 0;
                facet = 0;
                pathState = "noclient";
                return false;
            }

            x = UOVar.CharPosX;
            y = UOVar.CharPosY;
            z = UOVar.CharPosZ;
            dir = (int)(UOVar.CharDir & 7);
            facet = (int)UOVar.CursKind;
            return true;
        }

        /// <summary>
        /// PATH FIND: plans from PathStart, on the world model plus the live overlay, releasing
        /// the interpreter lock while files open and the search runs. The goal is kept for
        /// PATH WALK/STEP and a walk in progress ends.
        /// </summary>
        private void PathFindSub()
        {
            PathPlanner planner = UOCmd.PathPlanner;

            UOCmd.PathWalker.Reset();
            pathCnt = 0;
            planner.StepCount = 0;

            if (!(parList[2].CardValid && parList[3].CardValid))
            {
                pathState = "error: path find {x} {y} [z]";
                return;
            }

            if (!PathStart(out int startX, out int startY, out int startZ, out _, out int facet))
            {
                return;
            }

            int goalX = (int)parList[2].Int;
            int goalY = (int)parList[3].Int;
            bool hasZ = parList[4].IntValid;
            int goalZ = hasZ ? (int)parList[4].Int : 0;

            pathGoalX = goalX;
            pathGoalY = goalY;
            pathGoalZ = goalZ;
            pathGoalHasZ = hasZ;
            pathGoalAcc = planner.AccuracyXY;
            pathGoalSet = true;

            bool ok = false;
            string error = string.Empty;
            PathResult result = PathResult.NoPath;

            interpreterLock.EndWrite();
            try
            {
                try
                {
                    LiveOverlay source = UOCmd.PathSource(facet);
                    if (source != null)
                    {
                        UOCmd.PathRefreshLive(facet);
                        result = planner.Find(
                            source, facet, startX, startY, startZ, -1,
                            goalX, goalY, goalZ, hasZ, delegate { return Brk; });
                        ok = true;
                    }
                }
                catch (Exception exception)
                {
                    error = exception.Message;
                }
            }
            finally
            {
                interpreterLock.BeginWrite();
            }

            if (error.Length > 0)
            {
                pathState = "error: " + error;
            }
            else if (!ok)
            {
                pathState = "nomap";
            }
            else
            {
                pathState = PathPlanner.ResultName(result);

                if (result == PathResult.Ok)
                {
                    pathCnt = planner.StepCount;
                    pathX = startX;
                    pathY = startY;
                    pathZ = startZ;
                    pathDir = -1;

                    if (pathCnt > 0)
                    {
                        PathStep last = planner.Steps[pathCnt - 1];
                        pathX = last.X;
                        pathY = last.Y;
                        pathZ = last.Z;
                        pathDir = last.Dir;
                    }
                }
                else
                {
                    planner.StepCount = 0;
                }
            }
        }

        /// <summary>PATH CAN: can a character stand at (x, y, z), with the planner's blocks?</summary>
        private void PathCanSub()
        {
            if (!(parList[2].CardValid && parList[3].CardValid))
            {
                pathState = "error: path can {x} {y} [z]";
                return;
            }

            if (!PathStart(out _, out _, out int startZ, out _, out int facet))
            {
                return;
            }

            int x = (int)parList[2].Int;
            int y = (int)parList[3].Int;
            int z = startZ;

            if (parList[4].IntValid)
            {
                z = (int)parList[4].Int;
            }

            LiveOverlay source;

            try
            {
                source = UOCmd.PathSource(facet);
                if (source != null)
                {
                    UOCmd.PathRefreshLive(facet);
                }
            }
            catch (Exception exception)
            {
                pathState = "error: " + exception.Message;
                return;
            }

            if (source == null)
            {
                pathState = "nomap";
                return;
            }

            bool ok = WalkRules.StandZ(source, x, y, ref z);

            PathPlanner planner = UOCmd.PathPlanner;
            for (int i = 0; i < planner.Blocks.Count; i++)
            {
                PathRect block = planner.Blocks[i];

                if (block.Facet == facet
                    && x >= block.X1 && x <= block.X2
                    && y >= block.Y1 && y <= block.Y2)
                {
                    ok = false;
                }
            }

            pathX = x;
            pathY = y;
            pathZ = 0;
            pathDir = -1;

            if (ok)
            {
                pathZ = z;
                pathState = "ok";
            }
            else
            {
                pathState = "blocked";
            }
        }

        /// <summary>
        /// PATH CHECK: the client's own step check. With {n}, step n of the last plan from the
        /// step before it, with the two flanks for a diagonal; otherwise an explicit x/y/z/dir.
        /// </summary>
        private void PathCheckSub()
        {
            PathPlanner planner = UOCmd.PathPlanner;

            pathX = 0;
            pathY = 0;
            pathZ = 0;
            pathDir = -1;

            bool raw = parList.Count > 3;

            if (raw)
            {
                if (!(parList[2].CardValid && parList[3].CardValid)
                    || parList.Count > 6
                    || (parList.Count > 4 && !parList[4].IntValid)
                    || (parList.Count > 5
                        && !(parList[5].CardValid && parList[5].Int <= 7)))
                {
                    pathState = "error: path check {n} | {x} {y} [z] [dir]";
                    return;
                }
            }
            else if (!parList[2].IntValid || parList.Count != 3)
            {
                pathState = "error: path check {n} | {x} {y} [z] [dir]";
                return;
            }
            else if (parList[2].Int < 1 || parList[2].Int > planner.StepCount)
            {
                pathState = "error: no step " + parList[2].Str + " (1.."
                    + IntToStr(planner.StepCount) + ")";
                return;
            }
            else if (planner.Steps[(int)parList[2].Int - 1].Dir == PathPlanner.DIR_LINK)
            {
                pathState = "error: step " + parList[2].Str + " is a link";
                return;
            }

            if (UOSel.Nr == 0)
            {
                pathState = "noclient";
                return;
            }

            StepCheck[] checks;
            int count;

            if (raw)
            {
                count = 1;
                checks = new StepCheck[1];
                checks[0].X = (int)parList[2].Int;
                checks[0].Y = (int)parList[3].Int;
                checks[0].Z = UOVar.CharPosZ;

                if (parList.Count > 4)
                {
                    checks[0].Z = (int)parList[4].Int;
                }

                checks[0].Dir = 0;
                if (parList.Count > 5)
                {
                    checks[0].Dir = (int)parList[5].Int;
                }
            }
            else
            {
                int step = (int)parList[2].Int;
                int x = planner.StartX;
                int y = planner.StartY;
                int z = planner.StartZ;

                if (step > 1)
                {
                    PathStep previous = planner.Steps[step - 2];
                    x = previous.X;
                    y = previous.Y;
                    z = previous.Z;
                }

                int direction = planner.Steps[step - 1].Dir & 7;
                count = (direction & 1) != 0 ? 3 : 1;
                checks = new StepCheck[count];

                PathStep target = planner.Steps[step - 1];
                checks[0].X = target.X;
                checks[0].Y = target.Y;
                checks[0].Z = z;
                checks[0].Dir = direction;

                for (int i = 1; i < count; i++)
                {
                    int flank = i == 1 ? (direction + 1) & 7 : (direction + 7) & 7;
                    checks[i].X = x + WalkRules.DirX[flank];
                    checks[i].Y = y + WalkRules.DirY[flank];
                    checks[i].Z = z;
                    checks[i].Dir = flank;
                }
            }

            if (!EventObj.StepInfo(checks))
            {
                pathState = "nocheck";
                return;
            }

            int refused = 0;
            while (refused < checks.Length && checks[refused].NewZ != -128)
            {
                refused++;
            }

            pathDir = checks[0].Dir;

            if (refused < checks.Length)
            {
                pathX = checks[refused].X;
                pathY = checks[refused].Y;
                pathState = "blocked";
            }
            else
            {
                pathX = checks[0].X;
                pathY = checks[0].Y;
                pathZ = checks[0].NewZ;
                pathState = "ok";
            }
        }

        /// <summary>PATH SET: every planner, walker and live-overlay option, one word each.</summary>
        private void PathSetSub()
        {
            PathPlanner planner = UOCmd.PathPlanner;
            PathWalker walker = UOCmd.PathWalker;

            string option = parList[2].StrU;
            string value = parList[3].StrU;

            if (option == "MODE")
            {
                if (value == "AUTO")
                {
                    walker.Mode = WalkMode.Auto;
                }
                else if (value == "CLIENT")
                {
                    walker.Mode = WalkMode.Client;
                }
                else if (value == "STEPS")
                {
                    walker.Mode = WalkMode.Steps;
                }
                else
                {
                    pathState = "error: path set mode auto|client|steps";
                    return;
                }

                pathState = "ok";
                return;
            }

            if (option == "MOBILES")
            {
                if (value == "BLOCK")
                {
                    UOCmd.PathLive.IgnoreMobiles = false;
                }
                else if (value == "IGNORE")
                {
                    UOCmd.PathLive.IgnoreMobiles = true;
                }
                else
                {
                    pathState = "error: path set mobiles block|ignore";
                    return;
                }

                pathState = "ok";
                return;
            }

            if (option == "DOORS")
            {
                if (value == "ON" || (parList[3].IntValid && parList[3].Int != 0))
                {
                    UOCmd.PathLive.OpenDoors = true;
                    UOCmd.PathLive.OpenHouseDoors = false;
                }
                else if (value == "ALL")
                {
                    UOCmd.PathLive.OpenDoors = true;
                    UOCmd.PathLive.OpenHouseDoors = true;
                }
                else if (value == "OFF" || (parList[3].IntValid && parList[3].Int == 0))
                {
                    UOCmd.PathLive.OpenDoors = false;
                    UOCmd.PathLive.OpenHouseDoors = false;
                }
                else
                {
                    pathState = "error: path set doors on|off|all";
                    return;
                }

                pathState = "ok";
                return;
            }

            if (option == "LOG")
            {
                if (value == "OFF")
                {
                    pathLogFile = string.Empty;
                }
                else if (value.Length == 0)
                {
                    pathState = "error: path set log {file}|off";
                    return;
                }
                else
                {
                    pathLogFile = parList[3].Str;
                    if (pathLogFile.Length < 2 || pathLogFile[1] != ':')
                    {
                        pathLogFile = CurrentPath() + pathLogFile;
                    }
                }

                pathState = "ok";
                return;
            }

            if (option == "BLOCKTIME")
            {
                if (!(parList[3].CardValid || ByteString.Pos("S", value) > 0))
                {
                    pathState = "error: path set blocktime {time}";
                    return;
                }

                walker.BlockLifeMs = unchecked(ParseTicksOrSeconds(parList[3], 0) * 50);
                pathState = "ok";
                return;
            }

            if (option == "DIFS")
            {
                if (value == "ON" || (parList[3].IntValid && parList[3].Int != 0))
                {
                    UOCmd.PathDifs = true;
                }
                else if (value == "OFF" || (parList[3].IntValid && parList[3].Int == 0))
                {
                    UOCmd.PathDifs = false;
                }
                else
                {
                    pathState = "error: path set difs on|off";
                    return;
                }

                pathState = "ok";
                return;
            }

            if (option == "TIMEOUT")
            {
                if (!(parList[3].CardValid || ByteString.Pos("S", value) > 0))
                {
                    pathState = "error: path set timeout {time}";
                    return;
                }

                planner.TimeoutMs = (int)unchecked(ParseTicksOrSeconds(parList[3], 0) * 50);
                pathState = "ok";
                return;
            }

            if (!parList[3].IntValid || parList[3].Int < 0)
            {
                pathState = "error: path set " + Latin1.AsciiLower(option)
                    + " needs a number of 0 or more";
                return;
            }

            long number = parList[3].Int;
            if (number > int.MaxValue)
            {
                number = int.MaxValue;
            }

            int integer = (int)number;

            if (option == "ACCURACY")
            {
                planner.AccuracyXY = integer;
            }
            else if (option == "ACCURACYZ")
            {
                planner.AccuracyZ = integer;
            }
            else if (option == "MAXNODES")
            {
                planner.MaxNodes = integer;
            }
            else if (option == "MARGIN")
            {
                planner.Margin = integer;
            }
            else if (option == "TURNCOST")
            {
                planner.TurnCost = integer;
            }
            else if (option == "HEURISTIC")
            {
                planner.Heuristic = integer;
            }
            else if (option == "DOORCOST")
            {
                UOCmd.PathLive.DoorCost = integer;
            }
            else if (option == "CHECK")
            {
                walker.CheckDist = integer;
            }
            else if (option == "LEAD")
            {
                if (integer < 1)
                {
                    pathState = "error: path set lead needs a number of 1 or more";
                    return;
                }

                walker.MaxDist = integer;
            }
            else
            {
                pathState = "error: unknown path option: " + parList[2].Str;
                return;
            }

            pathState = "ok";
        }

        /// <summary>PATH BLOCK/UNBLOCK/AVOID: one rectangle, optional cost and facet.</summary>
        private void PathAreaSub(string sub)
        {
            PathPlanner planner = UOCmd.PathPlanner;
            int count = parList.Count - 2;
            int[] numbers = new int[6];

            for (int i = 0; i < 6; i++)
            {
                numbers[i] = 0;

                if (i < count)
                {
                    if (!parList[i + 2].IntValid)
                    {
                        count = -1;
                    }
                    else
                    {
                        numbers[i] = (int)parList[i + 2].Int;
                    }
                }

                if (count < 0)
                {
                    break;
                }
            }

            int facet = PathFacet();

            if (sub == "AVOID")
            {
                if (count < 5 || count > 6)
                {
                    pathState = "error: path avoid {x} {y} {x2} {y2} {cost} [facet]";
                    return;
                }

                if (count == 6)
                {
                    facet = numbers[5];
                }

                planner.AddAvoid(
                    facet, numbers[0], numbers[1], numbers[2], numbers[3], numbers[4]);
                pathState = "ok";
                return;
            }

            if (count < 2 || count > 5)
            {
                pathState = "error: path " + Latin1.AsciiLower(sub)
                    + " {x} {y} [{x2} {y2}] [facet]";
                return;
            }

            if (count <= 3)
            {
                if (count == 3)
                {
                    facet = numbers[2];
                }

                numbers[2] = numbers[0];
                numbers[3] = numbers[1];
            }
            else if (count == 5)
            {
                facet = numbers[4];
            }

            if (sub == "BLOCK")
            {
                planner.AddBlock(facet, numbers[0], numbers[1], numbers[2], numbers[3]);
            }
            else
            {
                planner.RemoveBlocks(facet, numbers[0], numbers[1], numbers[2], numbers[3]);
            }

            pathState = "ok";
        }

        /// <summary>PATH LINK: a one-way jump, cost 100 by default.</summary>
        private void PathLinkSub()
        {
            int count = parList.Count - 2;
            int[] numbers = new int[8];

            if (count < 6 || count > 8)
            {
                count = -1;
            }

            for (int i = 0; i < count; i++)
            {
                if (!parList[i + 2].IntValid)
                {
                    count = -1;
                    break;
                }

                numbers[i] = (int)parList[i + 2].Int;
            }

            if (count < 0)
            {
                pathState = "error: path link {x} {y} {z} {x2} {y2} {z2} [cost] [facet]";
                return;
            }

            int cost = PathPlanner.STEP_COST;
            if (count >= 7)
            {
                cost = numbers[6];
            }

            int facet = PathFacet();
            if (count == 8)
            {
                facet = numbers[7];
            }

            UOCmd.PathPlanner.AddLink(
                facet, numbers[0], numbers[1], numbers[2],
                numbers[3], numbers[4], numbers[5], cost);
            pathState = "ok";
        }

        /// <summary>PATH GO: plan from the character and walk there until the walk ends.</summary>
        private void PathGoSub()
        {
            if (!(parList[2].CardValid && parList[3].CardValid)
                || (parList.Count > 4 && !parList[4].IntValid)
                || (parList.Count > 5 && !parList[5].CardValid))
            {
                pathState = "error: path go {x} {y} [z] [accuracy] [timeout]";
                return;
            }

            pathGoalX = (int)parList[2].Int;
            pathGoalY = (int)parList[3].Int;
            pathGoalHasZ = parList.Count > 4;
            pathGoalZ = 0;

            if (pathGoalHasZ)
            {
                pathGoalZ = (int)parList[4].Int;
            }

            pathGoalAcc = UOCmd.PathPlanner.AccuracyXY;
            if (parList.Count > 5)
            {
                pathGoalAcc = (int)parList[5].Int;
            }

            pathGoalSet = true;

            uint timeout = 0;
            if (parList.Count > 6)
            {
                timeout = unchecked(ParseTicksOrSeconds(parList[6], 0) * 50);
            }

            PathWalkRun(true, false, timeout);
        }

        /// <summary>The walk behind GO, WALK and STEP.</summary>
        private void PathWalkRun(bool fresh, bool oneTick, uint timeout)
        {
            PathWalker walker = UOCmd.PathWalker;

            if (UOSel.Nr == 0)
            {
                walker.Reset();
                pathState = "noclient";
                return;
            }

            if (pathCli == null)
            {
                pathCli = new InterpreterWalkClient(this);
            }

            walker.OnLog = pathLogFile.Length > 0 ? new WalkLog(PathLogLine) : null;

            try
            {
                if (UOCmd.PathSource((int)UOVar.CursKind) == null)
                {
                    walker.Reset();
                    pathState = "nomap";
                    return;
                }

                if (fresh || walker.State != WalkState.Walking)
                {
                    if (!pathGoalSet)
                    {
                        pathState = "error: nothing to walk: path find or path go first";
                        return;
                    }

                    if (!walker.Start(
                        pathCli, pathGoalX, pathGoalY, pathGoalZ,
                        pathGoalHasZ, pathGoalAcc, !fresh))
                    {
                        pathState = walker.State == WalkState.Blocked
                            ? PathPlanner.ResultName(walker.PlanResult)
                            : PathWalker.StateName(walker.State);
                        PathShowRoute();
                        return;
                    }
                }

                WalkState result = oneTick
                    ? walker.Tick(pathCli)
                    : walker.Run(pathCli, timeout);

                pathState = PathWalker.StateName(result);
            }
            catch (Exception exception)
            {
                walker.Reset();
                pathState = "error: " + exception.Message;
                return;
            }

            PathShowRoute();
        }

        private void PathShowRoute()
        {
            PathPlanner planner = UOCmd.PathPlanner;
            pathCnt = planner.StepCount;

            if (pathCnt == 0)
            {
                return;
            }

            PathStep last = planner.Steps[pathCnt - 1];
            pathX = last.X;
            pathY = last.Y;
            pathZ = last.Z;
            pathDir = last.Dir;
        }

        private void PathLogLine(string line)
        {
            try
            {
                File.AppendAllText(pathLogFile, line + "\r\n");
            }
            catch (Exception)
            {
                pathLogFile = string.Empty;
            }
        }

        /// <summary>
        /// The interpreter's view of the client for the walker: position, the three movement
        /// calls, the journal refusal check, live objects, the clock and Delay. Paused time is
        /// subtracted from Now so a Pause does not count as standing still.
        /// </summary>
        private sealed class InterpreterWalkClient : WalkClient
        {
            private readonly Interpreter interp;
            private uint mark;
            private long pausedMs;

            public InterpreterWalkClient(Interpreter interp)
            {
                this.interp = interp;
            }

            public override bool Position(out int x, out int y, out int z, out int dir, out int facet)
            {
                x = 0;
                y = 0;
                z = 0;
                dir = 0;
                facet = 0;

                if (interp.UOSel.Nr == 0)
                {
                    return false;
                }

                x = interp.UOVar.CharPosX;
                y = interp.UOVar.CharPosY;
                z = interp.UOVar.CharPosZ;
                dir = (int)(interp.UOVar.CharDir & 7);
                facet = (int)interp.UOVar.CursKind;
                return true;
            }

            public override void PathFind(int x, int y, int z)
            {
                interp.EventObj.Pathfind((uint)x, (uint)y, z);
            }

            /// <summary>The walk macro numbers directions from north-west; #CharDir from north.</summary>
            public override void Step(int dir)
            {
                interp.EventObj.Macro(5, (uint)((dir + 1) & 7));
            }

            public override void OpenDoor()
            {
                interp.EventObj.Macro(12, 0);
            }

            public override void MarkJournal()
            {
                interp.UpdateJournal();
                mark = interp.JIndex;
            }

            public override bool CantGetThere()
            {
                interp.UpdateJournal();
                if (interp.JIndex <= mark)
                {
                    return false;
                }

                uint count = interp.JIndex - mark;
                if (count > 100)
                {
                    count = 100;
                }

                mark = interp.JIndex;

                for (uint i = 0; i < count; i++)
                {
                    if (ByteString.Pos(
                        "can't get there",
                        Latin1.AsciiLower(interp.UOCmd.JournalLine(i))) > 0)
                    {
                        return true;
                    }
                }

                return false;
            }

            public override void LiveObjects(int x, int y, out LiveObj[] objects)
            {
                interp.UOCmd.PathLiveObjects(x, y, LiveOverlay.RANGE, out objects);
            }

            public override long Now()
            {
                return Environment.TickCount64 - pausedMs;
            }

            public override bool Wait(uint ms)
            {
                long before = Environment.TickCount64;
                bool result = interp.Delay(ms);
                long elapsed = Environment.TickCount64 - before;

                if (elapsed > ms + 250)
                {
                    pausedMs += elapsed - ms;
                }

                return result;
            }

            public override bool CheckSteps(StepCheck[] checks)
            {
                return interp.EventObj.StepInfo(checks);
            }

            public override bool CanPathFind()
            {
                return interp.UOSel.CstDb.EPATHFINDADDR != 0;
            }

            public override void Busy(bool on)
            {
                if (on)
                {
                    interp.CS.EndWrite();
                }
                else
                {
                    interp.CS.BeginWrite();
                }
            }

            public override Func<bool> StopFlag()
            {
                return delegate { return interp.Brk; };
            }

            public override bool Mounted()
            {
                return interp.UOCmd.CharMount(out _, out _);
            }
        }
    }
}
