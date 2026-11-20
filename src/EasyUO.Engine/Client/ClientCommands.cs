using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using EasyUO.Common;
using EasyUO.Common.Interop;
using EasyUO.Common.Memory;
using EasyUO.Engine.ClientData;
using EasyUO.Engine.Pathfinding;
using EasyUO.Engine.World;

namespace EasyUO.Engine.Client
{
    /// <summary>
    /// Port of <c>uo/uocommands.pas</c>'s <c>TUOCmd</c>: the commands of a script tab -- key,
    /// click, move, msg, finditem, findjournal, getskill, getpix, the tile queries, the shop gump,
    /// the buff bar, and the pathfinder's world plumbing.
    ///
    /// The class is the Pascal object's shape: one commands object per script tab, holding the
    /// client selector and the variables of that tab, and answering the command layer through
    /// plain methods and public result fields (which is how the interpreter reads them). The parts
    /// with a life of their own were split into collaborators and are reached through
    /// <see cref="Items"/>, <see cref="Journal"/>, <see cref="Buffs"/> and <see cref="Shop"/>:
    ///
    ///   - <see cref="ClientMemory"/> is the one door to the client's bytes.
    ///   - <see cref="ItemScanner"/> is the object-list scan, its ignore list and its filters.
    ///   - <see cref="JournalReader"/> is the journal ring.
    ///   - <see cref="BuffBar"/> is the buff bar.
    ///   - <see cref="ShopReader"/> is the shop and bill gumps.
    ///
    /// The split is the only structural change; every read, offset, gate and quirk is the
    /// original's, including the ones the Pascal headers call out: an item's container position is
    /// added to its own, the journal keeps only the low byte of UTF-16 text, a mounted character's
    /// steps go out at the mounted pace, and the pathfinder opens its world model lazily from the
    /// selected client's folder.
    /// </summary>
    public sealed class ClientCommands
    {
        private readonly ClientSelector selector;
        private readonly ClientVariables variables;
        private readonly DelayFunc delay;

        private TileData tile;
        private WalkMap walkMap;

        public ClientCommands(ClientSelector selector, ClientVariables variables, DelayFunc delay)
            : this(selector, variables, delay, null)
        {
        }

        /// <summary>
        /// The memory seam is a parameter so a test can stand in for the client process, as the
        /// Pascal object's virtual <c>RWV</c> did.
        /// </summary>
        public ClientCommands(
            ClientSelector selector, ClientVariables variables, DelayFunc delay, ClientMemory memory)
        {
            if (selector == null)
            {
                throw new ArgumentNullException(nameof(selector));
            }

            if (variables == null)
            {
                throw new ArgumentNullException(nameof(variables));
            }

            this.selector = selector;
            this.variables = variables;
            this.delay = delay;

            Memory = memory ?? new ClientMemory(selector);
            Items = new ItemScanner(Memory, variables);
            Journal = new JournalReader(Memory);
            Buffs = new BuffBar(Memory);
            Shop = new ShopReader(Memory);

            PathPlanner = new PathPlanner();
            PathDifs = false;
            PathLive = new LiveOverlay();
            PathWalker = new PathWalker(PathPlanner, PathLive);
        }

        /// <summary>The one door to the client's memory.</summary>
        public ClientMemory Memory { get; private set; }

        /// <summary>The client data table of the selected client.</summary>
        public CstDb Cst
        {
            get { return Memory.Cst; }
        }

        public ItemScanner Items { get; private set; }

        public JournalReader Journal { get; private set; }

        public BuffBar Buffs { get; private set; }

        public ShopReader Shop { get; private set; }

        // Results of the last command, as the Pascal object's public fields.

        /// <summary>The item <c>finditem</c> selected.</summary>
        public ItemRes ItemRes
        {
            get { return Items.Result; }
        }

        /// <summary>How many items the current filters hold.</summary>
        public uint ItemCnt
        {
            get { return Items.Count; }
        }

        public uint SkillReal;
        public uint SkillNorm;
        public uint SkillCap;
        public uint SkillLock;

        public uint JournalRef
        {
            get { return Journal.Reference; }
        }

        public uint JournalCnt
        {
            get { return Journal.Count; }
        }

        public string JournalStr
        {
            get { return Journal.Text; }
        }

        public uint JournalCol
        {
            get { return Journal.Colour; }
        }

        public uint TileType;
        public int TileZ;
        public string TileName = string.Empty;
        public uint TileFlags;

        public uint ContKind;
        public string ContName = string.Empty;
        public int ContX;
        public int ContY;
        public uint ContSX;
        public uint ContSY;
        public uint ContHP;
        public uint ContID;
        public uint ContType;

        public ShopInfo ShopInfo;

        /// <summary>The pathfinder's options, rules and last route.</summary>
        public PathPlanner PathPlanner { get; private set; }

        /// <summary>Read the dif files (<c>path set difs</c>).</summary>
        public bool PathDifs;

        /// <summary>The world model plus what the client holds.</summary>
        public LiveOverlay PathLive { get; private set; }

        public PathWalker PathWalker { get; private set; }

        // The scripts' own memory access.

        public bool ClientAttached
        {
            get { return Memory.ClientAttached; }
        }

        public void RWV(bool write, uint address, byte[] buffer, int offset, int count)
        {
            Memory.RWV(write, address, buffer, offset, count);
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Client lifecycle.

        /// <summary>
        /// Starts the client recorded for this tab (or the last one EasyUO started), with the
        /// original's two patches: a splash-screen remover and the multi-client warning, both found
        /// by byte signature in the suspended process. With <paramref name="switchTo"/>, waits for
        /// the new process to appear in the client list and selects it.
        /// </summary>
        public bool OpenClient(bool switchTo)
        {
            // The splash remover: the pattern's 0x01 bytes are wildcards; the byte to patch is nine
            // bytes in.
            const string SplashRemover = "\x8B\x01\x24\x01\x8B\x01\x24\x01\x89\x86\xC0\x00";
            const int SplashRemoverOffset = 9;

            // The multi-client warning: patch its first byte.
            const string MultiClientWarning = "\x85\xC0\x8B\x1D\x01\x01\x01\x01\x74\x01\x6A\x04\x68";
            const int MultiClientWarningOffset = 0;

            string path = selector.ExePath;
            path = ReadClientPathFromRegistry(path);
            if (!File.Exists(path))
            {
                return false;
            }

            if (!NativeMethods.CreateProcessSuspended(
                path, Path.GetDirectoryName(path) ?? string.Empty, out IntPtr process, out IntPtr thread, out uint processId))
            {
                return false;
            }

            try
            {
                uint address = PeImage.SearchMem(
                    NativeMethods.ToHandleValue(process), SplashRemover, '\x01');
                if (address + SplashRemoverOffset > 0xFF)
                {
                    byte[] patch = { 0x9E };
                    ProcessMemory.WriteMem(NativeMethods.ToHandleValue(process), address + SplashRemoverOffset, patch);
                }

                address = PeImage.SearchMem(NativeMethods.ToHandleValue(process), MultiClientWarning, '\x01');
                if (address + MultiClientWarningOffset > 0xFF)
                {
                    byte[] patch = { 0x31 };
                    ProcessMemory.WriteMem(NativeMethods.ToHandleValue(process), address + MultiClientWarningOffset, patch);
                }

                NativeMethods.ResumeThread(thread);

                if (!switchTo)
                {
                    return true;
                }

                for (int i = 0; i < 40; i++)
                {
                    if (delay != null && !delay(250))
                    {
                        return false;
                    }

                    for (uint j = 1; j <= selector.Cnt; j++)
                    {
                        if (selector.GetPID(j) == processId)
                        {
                            selector.SelectClient(j);
                            return true;
                        }
                    }
                }

                return false;
            }
            finally
            {
                NativeMethods.CloseHandle(process);
                NativeMethods.CloseHandle(thread);
            }
        }

        /// <summary>Asks the selected client's window to close.</summary>
        public void CloseClient()
        {
            NativeMethods.PostMessage(
                NativeMethods.ToHandle(selector.HWnd), NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        }

        /// <summary>
        /// The path the tab's client was started from: the one this selector knows, else the one
        /// EasyUO remembers. A registry that cannot be written leaves the remembered path alone.
        /// </summary>
        private static string ReadClientPathFromRegistry(string current)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey key =
                    Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\EasyUO"))
                {
                    if (key == null)
                    {
                        return current ?? string.Empty;
                    }

                    if (string.IsNullOrEmpty(current))
                    {
                        return key.GetValue("ExePath") as string ?? string.Empty;
                    }

                    key.SetValue("ExePath", current);
                    return current;
                }
            }
            catch (Exception)
            {
                // A locked-down registry is no reason to raise out of a command.
                return current ?? string.Empty;
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Containers and shops.

        /// <summary>Reads container <paramref name="index"/> into the <c>Cont*</c> fields.</summary>
        public bool GetCont(uint index)
        {
            ContKind = 0;
            ContName = string.Empty;
            ContX = 0;
            ContY = 0;
            ContSX = 0;
            ContSY = 0;
            ContID = 0;
            ContType = 0;
            ContHP = 0;

            uint container;
            if (!variables.GetContAddr(out container, (int)index))
            {
                return false;
            }

            CstDb cst = Cst;

            ContKind = Memory.ReadU16(container);
            ContX = unchecked((int)Memory.ReadU32(container + cst.BCONTX));
            ContY = unchecked((int)Memory.ReadU32(container + cst.BCONTX + 4));
            ContSX = Memory.ReadU32(container + cst.BCONTSIZEX);
            ContSY = Memory.ReadU32(container + cst.BCONTSIZEX + 4);

            uint namePointer = Memory.ReadU32(container + 0x08);
            ContName = Memory.ReadFixedText(namePointer, 64);

            if (ContName == "status gump")
            {
                ContHP = Memory.ReadU32(container + cst.BCONTNEXT + 0x92);
                if (ContHP >> 16 > 0)
                {
                    ContHP = (uint)((ushort)ContHP * 100 / (int)(ContHP >> 16));
                }
            }

            uint item = Memory.ReadU32(container + cst.BCONTITEM);
            if (item == 0)
            {
                return true;
            }

            ContID = Memory.ReadU32(item + cst.BITEMID);
            ContType = Memory.ReadU16(item + cst.BITEMTYPE);
            return true;
        }

        /// <summary>Reads the client's shop gump into <see cref="ShopInfo"/>.</summary>
        public bool GetShopInfo()
        {
            ShopInfo info;
            bool result = Shop.GetShopInfo(out info);
            ShopInfo = info;
            return result;
        }

        /// <summary>Sets the quantity of one line of the open bill gump.</summary>
        public bool SetShopItem(uint id, uint quantity)
        {
            return Shop.SetQuantity(id, quantity);
        }

        ////////////////////////////////////////////////////////////////////////////////
        // The tile data.

        /// <summary>
        /// Opens the tile files of the selected client's folder. True when the folder exists, even
        /// when the files do not: the original answered true there too, and every query then
        /// answers "no such tile".
        /// </summary>
        public bool TileInit(bool noOverrides = false)
        {
            string folder = Path.GetDirectoryName(selector.ExePath);
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            {
                return false;
            }

            tile?.Dispose();
            tile = null;
            tile = new TileData(folder, !noOverrides, Cst);
            return true;
        }

        /// <summary>How many layers a tile has, the map tile included; 0 before <see cref="TileInit"/>.</summary>
        public uint TileCnt(uint x, uint y, int facet = -1)
        {
            if (tile == null)
            {
                return 0;
            }

            if (facet < 0)
            {
                facet = (int)variables.CursKind;
            }

            byte count;
            if (!tile.GetLayerCount((ushort)x, (ushort)y, (byte)facet, out count))
            {
                return 0;
            }

            return (uint)count + 1;
        }

        /// <summary>Reads layer <paramref name="layer"/> of a tile (1-based) into the <c>Tile*</c> fields.</summary>
        public bool TileGet(uint x, uint y, uint layer, int facet = -1)
        {
            do
            {
                if (tile == null)
                {
                    break;
                }

                if (facet < 0)
                {
                    facet = (int)variables.CursKind;
                }

                ushort type;
                sbyte z;
                string name;
                uint flags;
                if (!tile.GetTileData(
                    (ushort)x, (ushort)y, (byte)facet, (byte)(layer - 1), out type, out z, out name, out flags))
                {
                    break;
                }

                TileType = type;
                TileZ = z;
                TileName = name;
                TileFlags = flags;
                return true;
            }
            while (false);

            TileType = 0;
            TileZ = 0;
            TileName = string.Empty;
            TileFlags = 0;
            return false;
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Pathfinding.

        /// <summary>
        /// The world model of the attached client's folder with <paramref name="facet"/> selected,
        /// or null when there is no client, or its folder lacks tiledata or the facet's files.
        /// Opened on first use, reopened when the folder, the tiledata format or
        /// <see cref="PathDifs"/> changes.
        /// </summary>
        public WalkMap PathMap(int facet)
        {
            if (selector.Nr == 0)
            {
                return null;
            }

            string folder = Path.GetDirectoryName(selector.ExePath);
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            {
                return null;
            }

            folder += Path.DirectorySeparatorChar;
            bool newTileData = (Cst.FFLAGS & 1) == 1;

            if (walkMap != null
                && (!string.Equals(walkMap.Folder, folder, StringComparison.OrdinalIgnoreCase)
                    || walkMap.NewTileData != newTileData
                    || walkMap.UseDifs != PathDifs))
            {
                walkMap.Dispose();
                walkMap = null;
            }

            if (walkMap == null)
            {
                walkMap = new WalkMap(folder, newTileData, PathDifs);
            }

            return walkMap.SelectFacet(facet) ? walkMap : null;
        }

        /// <summary>
        /// The live overlay on the facet's world model (null without one, as <see cref="PathMap"/>).
        /// Its objects stay as they are: <see cref="PathRefreshLive"/> or the walker fill them.
        /// </summary>
        public LiveOverlay PathSource(int facet)
        {
            WalkMap map = PathMap(facet);
            if (map == null)
            {
                return null;
            }

            PathLive.Base = map;
            PathLive.TileInfo = map.StaticInfo;
            PathLive.Facet = facet;
            PathLive.SelfID = variables.CharID;
            return PathLive;
        }

        /// <summary>
        /// Fills the live overlay with what the client holds around the character when the facet is
        /// the character's; else empties it. The learned blocks stay either way.
        /// </summary>
        public void PathRefreshLive(int facet)
        {
            if (selector.Nr > 0 && (int)variables.CursKind == facet)
            {
                LiveObj[] objects;
                PathLiveObjects(variables.CharPosX, variables.CharPosY, LiveOverlay.RANGE, out objects);
                PathLive.SetObjects(objects);
            }
            else
            {
                PathLive.ClearObjects();
            }
        }

        /// <summary>
        /// What the client holds within <paramref name="range"/> tiles of (x, y), for the walker's
        /// live overlay. Ground items and mobiles come from the item list <c>finditem</c> reads
        /// (<c>CHARPTR</c>): an item's serial has bit <c>$40000000</c>, a mobile's has not, and a
        /// kind other than 1 is in a container. House pieces come from where the build keeps the
        /// ones it has drawn (<c>MULTILIST</c> on modern builds, the world grid of the fixed-base
        /// ones); from the grid only the static objects a house owns count, since the rest are the
        /// map's own statics the world model already has. The grid wraps, so an object counts only
        /// in the cell its own X,Y select.
        /// </summary>
        public void PathLiveObjects(int x, int y, int range, out LiveObj[] objects)
        {
            const int MaxObjects = 100000;   // objects read per list at most
            const int MaxCellObjects = 64;   // objects read per grid cell at most

            List<LiveObj> found = new List<LiveObj>();
            objects = Array.Empty<LiveObj>();
            if (!Memory.ClientAttached)
            {
                return;
            }

            CstDb cst = Cst;

            void Add(LiveObj obj)
            {
                if (Math.Abs(obj.X - x) > range || Math.Abs(obj.Y - y) > range)
                {
                    return;
                }

                found.Add(obj);
            }

            byte[] buffer;

            // Ground items and mobiles.
            uint next = Memory.ReadU32(cst.CHARPTR);
            int i = 0;
            while (next > 0 && i < MaxObjects)
            {
                buffer = new byte[cst.BITEMID + 0x10];
                Memory.Read(next, buffer, buffer.Length);

                uint following = BitConverter.ToUInt32(buffer, (int)(cst.BITEMID + 0x0C));
                i++;

                if (buffer[(int)cst.BPOS - 4] == 1)
                {
                    LiveObj obj;
                    obj.ID = BitConverter.ToUInt32(buffer, (int)cst.BITEMID);
                    obj.X = BitConverter.ToInt16(buffer, (int)cst.BPOS);
                    obj.Y = BitConverter.ToInt16(buffer, (int)(cst.BPOS + 2));
                    obj.Z = BitConverter.ToInt16(buffer, (int)(cst.BPOS + 4));
                    obj.Graphic = BitConverter.ToUInt16(buffer, (int)cst.BITEMTYPE);
                    obj.Kind = (obj.ID & 0x40000000) != 0 ? LiveKind.Item : LiveKind.Mobile;
                    Add(obj);
                }

                next = following;
            }

            int posOffset = (int)cst.BPOS;
            int typeOffset = (int)cst.BITEMTYPE;
            LiveObj multi;
            multi.ID = 0;
            multi.X = 0;
            multi.Y = 0;
            multi.Z = 0;
            multi.Graphic = 0;
            multi.Kind = LiveKind.Multi;

            // The list of drawn house pieces (modern builds).
            uint nextOffset = cst.BMULTINEXT;
            uint need = 0;
            void Fit(uint offset)
            {
                if (offset > need)
                {
                    need = offset;
                }
            }

            Fit(nextOffset + 4);
            Fit((uint)posOffset + 6);
            Fit((uint)typeOffset + 2);

            if (cst.MULTILIST != 0 && nextOffset != 0 && need <= ObjectRecordSize)
            {
                next = Memory.ReadU32(cst.MULTILIST);
                int k = 0;
                while (next > 0 && k < MaxObjects)
                {
                    buffer = new byte[need];
                    Memory.Read(next, buffer, buffer.Length);

                    next = BitConverter.ToUInt32(buffer, (int)nextOffset);
                    k++;

                    multi.X = BitConverter.ToInt16(buffer, posOffset);
                    multi.Y = BitConverter.ToInt16(buffer, posOffset + 2);
                    multi.Z = BitConverter.ToInt16(buffer, posOffset + 4);
                    multi.Graphic = BitConverter.ToUInt16(buffer, typeOffset);
                    Add(multi);
                }
            }

            // The world grid (fixed-base builds): the static objects that belong to a house.
            uint size = cst.BGRIDSIZE;
            nextOffset = cst.BGRIDNEXT;
            uint ownerOffset = cst.BMULTIOWNER;
            uint staticType = cst.STATICVT;

            need = 4;
            Fit(nextOffset + 4);
            Fit(ownerOffset + 4);
            Fit((uint)posOffset + 6);
            Fit((uint)typeOffset + 2);

            if (cst.WORLDGRID != 0 && staticType != 0 && nextOffset != 0 && ownerOffset != 0
                && size >= 8 && size <= 1024 && need <= ObjectRecordSize)
            {
                byte[] gridBytes = new byte[size * size * 4];
                Memory.Read(cst.WORLDGRID, gridBytes, gridBytes.Length);

                for (int cell = 0; cell < (int)(size * size); cell++)
                {
                    uint node = BitConverter.ToUInt32(gridBytes, cell * 4);
                    int k = 0;

                    while (node > 0 && k < MaxCellObjects)
                    {
                        buffer = new byte[need];
                        Memory.Read(node, buffer, buffer.Length);

                        next = BitConverter.ToUInt32(buffer, (int)nextOffset);
                        k++;

                        if (BitConverter.ToUInt32(buffer, 0) != staticType
                            || BitConverter.ToUInt32(buffer, (int)ownerOffset) == 0)
                        {
                            node = next;
                            continue;
                        }

                        multi.X = BitConverter.ToInt16(buffer, posOffset);
                        multi.Y = BitConverter.ToInt16(buffer, posOffset + 2);
                        if (multi.X < 0 || multi.Y < 0
                            || ((uint)multi.Y % size) * size + ((uint)multi.X % size) != (uint)cell)
                        {
                            node = next;
                            continue;
                        }

                        multi.Z = BitConverter.ToInt16(buffer, posOffset + 4);
                        multi.Graphic = BitConverter.ToUInt16(buffer, typeOffset);
                        Add(multi);
                        node = next;
                    }
                }
            }

            objects = found.ToArray();
        }

        /// <summary>
        /// Plans from (sx, sy, sz) to (gx, gy) and gz when <paramref name="hasZ"/>: on the world
        /// model, what the client holds around the character and the learned blocks.
        /// <paramref name="state"/> is PATH FIND's <c>#PathState</c>.
        /// </summary>
        public bool PathFindFrom(
            int facet, int sx, int sy, int sz, int gx, int gy, int gz, bool hasZ, out string state)
        {
            PathPlanner.StepCount = 0;

            if (selector.Nr == 0)
            {
                state = "noclient";
                return false;
            }

            PathResult result;
            try
            {
                LiveOverlay source = PathSource(facet);
                if (source == null)
                {
                    state = "nomap";
                    return false;
                }

                PathRefreshLive(facet);
                result = PathPlanner.Find(source, facet, sx, sy, sz, -1, gx, gy, gz, hasZ, null);
            }
            catch (Exception error)
            {
                PathPlanner.StepCount = 0;
                state = "error: " + error.Message;
                return false;
            }

            state = PathPlanner.ResultName(result);
            bool found = result == PathResult.Ok;
            if (!found)
            {
                PathPlanner.StepCount = 0;
            }

            return found;
        }

        /// <summary>
        /// Can a character stand on (x, y) of <paramref name="facet"/>, and at what height (the floor
        /// nearest <paramref name="z"/>; z becomes it)? <paramref name="state"/> is ok, blocked,
        /// noclient, nomap or <c>error: ...</c>.
        /// </summary>
        public bool PathCanAt(int facet, int x, int y, ref int z, out string state)
        {
            bool result;
            try
            {
                LiveOverlay source = PathSource(facet);
                if (selector.Nr == 0)
                {
                    state = "noclient";
                    return false;
                }

                if (source == null)
                {
                    state = "nomap";
                    return false;
                }

                PathRefreshLive(facet);
                result = WalkRules.StandZ(source, x, y, ref z);
            }
            catch (Exception error)
            {
                state = "error: " + error.Message;
                return false;
            }

            for (int i = 0; i < PathPlanner.Blocks.Count; i++)
            {
                PathRect block = PathPlanner.Blocks[i];
                if (block.Facet == facet
                    && x >= block.X1 && x <= block.X2 && y >= block.Y1 && y <= block.Y2)
                {
                    result = false;
                }
            }

            state = result ? "ok" : "blocked";
            return result;
        }

        /// <summary>
        /// The last plan's steps, 6 bytes each: X and Y (2 bytes each, low byte first), Z (1 byte,
        /// signed) and the direction (1 byte).
        /// </summary>
        public byte[] PathPacked()
        {
            byte[] result = new byte[6 * PathPlanner.StepCount];

            for (int i = 0; i < PathPlanner.StepCount; i++)
            {
                PathStep step = PathPlanner.Steps[i];
                result[6 * i] = (byte)step.X;
                result[6 * i + 1] = (byte)(step.X >> 8);
                result[6 * i + 2] = (byte)step.Y;
                result[6 * i + 3] = (byte)(step.Y >> 8);
                result[6 * i + 4] = (byte)step.Z;
                result[6 * i + 5] = (byte)step.Dir;
            }

            return result;
        }

        /// <summary>
        /// One of PATH SET's planning options, by name (any case), its value as text. The timeout is
        /// in milliseconds. The walker's options are refused: uo.dll doesn't walk. Answers "ok" or
        /// <c>error: ...</c>.
        /// </summary>
        public string PathSetOption(string option, string value)
        {
            string o = (option ?? string.Empty).Trim().ToUpperInvariant();
            string v = (value ?? string.Empty).Trim().ToUpperInvariant();

            if (o == "DIFS")
            {
                if (v == "ON" || v == "1")
                {
                    PathDifs = true;
                }
                else if (v == "OFF" || v == "0")
                {
                    PathDifs = false;
                }
                else
                {
                    return "error: difs on|off";
                }

                return "ok";
            }

            if (o == "MOBILES")
            {
                if (v == "BLOCK")
                {
                    PathLive.IgnoreMobiles = false;
                }
                else if (v == "IGNORE")
                {
                    PathLive.IgnoreMobiles = true;
                }
                else
                {
                    return "error: mobiles block|ignore";
                }

                return "ok";
            }

            if (o == "DOORS")
            {
                if (v == "ON" || v == "1")
                {
                    PathLive.OpenDoors = true;
                    PathLive.OpenHouseDoors = false;
                }
                else if (v == "ALL")
                {
                    PathLive.OpenDoors = true;
                    PathLive.OpenHouseDoors = true;
                }
                else if (v == "OFF" || v == "0")
                {
                    PathLive.OpenDoors = false;
                    PathLive.OpenHouseDoors = false;
                }
                else
                {
                    return "error: doors on|off|all";
                }

                return "ok";
            }

            if (o == "MODE" || o == "LEAD" || o == "BLOCKTIME" || o == "LOG" || o == "CHECK")
            {
                return "error: " + o.ToLowerInvariant() + " is a walking option, and uo.dll doesn't walk";
            }

            if (o != "ACCURACY" && o != "ACCURACYZ" && o != "MAXNODES" && o != "TIMEOUT"
                && o != "MARGIN" && o != "TURNCOST" && o != "HEURISTIC" && o != "DOORCOST")
            {
                return "error: unknown path option: " + option;
            }

            long number;
            if (!TryParseInteger(v, out number) || number < 0)
            {
                return "error: " + o.ToLowerInvariant() + " needs a number of 0 or more";
            }

            if (number > int.MaxValue)
            {
                number = int.MaxValue;
            }

            int n = (int)number;
            if (o == "ACCURACY")
            {
                PathPlanner.AccuracyXY = n;
            }
            else if (o == "ACCURACYZ")
            {
                PathPlanner.AccuracyZ = n;
            }
            else if (o == "MAXNODES")
            {
                PathPlanner.MaxNodes = n;
            }
            else if (o == "TIMEOUT")
            {
                PathPlanner.TimeoutMs = n;
            }
            else if (o == "MARGIN")
            {
                PathPlanner.Margin = n;
            }
            else if (o == "TURNCOST")
            {
                PathPlanner.TurnCost = n;
            }
            else if (o == "HEURISTIC")
            {
                PathPlanner.Heuristic = n;
            }
            else
            {
                PathLive.DoorCost = n;
            }

            return "ok";
        }

        /// <summary>
        /// <c>TryStrToInt64</c>: decimal, or hexadecimal when prefixed with <c>$</c> or <c>0x</c>.
        /// </summary>
        private static bool TryParseInteger(string text, out long value)
        {
            if (text.StartsWith("$", StringComparison.Ordinal))
            {
                return long.TryParse(
                    text.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
            }

            if (text.StartsWith("0X", StringComparison.OrdinalIgnoreCase))
            {
                return long.TryParse(
                    text.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
            }

            return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Journal.

        /// <summary>Copies the journal entries newer than <paramref name="oldReference"/>; see <see cref="JournalReader.Scan"/>.</summary>
        public bool ScanJournal(uint oldReference)
        {
            return Journal.Scan(oldReference);
        }

        /// <summary>Hands line <paramref name="index"/> of the last scan to the script.</summary>
        public void GetJournal(uint index)
        {
            Journal.Get(index);
        }

        /// <summary>Line <paramref name="index"/> of the last scan, without touching the selected line.</summary>
        public string JournalLine(uint index)
        {
            return Journal.Line(index);
        }

        /// <summary>As <see cref="JournalLine"/>, with its colour; false past the last line.</summary>
        public bool JournalEntry(uint index, out string text, out uint colour)
        {
            return Journal.Entry(index, out text, out colour);
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Items.

        public void ScanItems(bool visibleOnly = true)
        {
            Items.Scan(visibleOnly);
        }

        public void GetItem(uint index)
        {
            Items.Get(index);
        }

        public void FilterItems(uint filter, uint value = 0xFFFFFFFF)
        {
            Items.Filter(filter, value);
        }

        public bool IgnoreItem(uint idType, string list = "")
        {
            return Items.Ignore(idType, list);
        }

        public bool IgnoreItemReset(string list = "")
        {
            return Items.IgnoreReset(list);
        }

        /// <summary>Hides an item the client is showing.</summary>
        public bool HideItem(uint id)
        {
            return Items.Hide(id);
        }

        public bool CharMount(out uint id, out uint type)
        {
            return Items.CharMount(out id, out type);
        }

        public uint MountID()
        {
            return Items.MountID();
        }

        public uint MountType()
        {
            return Items.MountType();
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Buff bar.

        public bool ScanBuffs(long filter = -1)
        {
            return Buffs.Scan(filter);
        }

        public void GetBuff(uint index)
        {
            Buffs.Get(index);
        }

        public void BuffSelect(uint position)
        {
            Buffs.Select(position);
        }

        public void BuffRefresh()
        {
            Buffs.Refresh();
        }

        public string ClilocText(uint id)
        {
            return Buffs.ClilocText(id);
        }

        public int BuffTimeNow()
        {
            return Buffs.TimeNow();
        }

        public bool BuffAvailable()
        {
            return Buffs.Supported;
        }

        public bool BuffBarOpen()
        {
            return Buffs.BarOpen;
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Skills, pixels, messages and input.

        /// <summary>Reads one skill's values by its name, the first four letters as the client spells them.</summary>
        public void GetSkill(string skill)
        {
            SkillReal = 0;
            SkillNorm = 0;
            SkillCap = 0;
            SkillLock = 0;

            string name = (skill ?? string.Empty).ToUpperInvariant();
            if (name.Length > 4)
            {
                name = name.Substring(0, 4);
            }

            int found = Skills.Find(0, Skills.List.Length - 1, name, Skills.List);
            if (found < 0)
            {
                return;
            }

            int code = Skills.List[found].Code;
            CstDb cst = Cst;

            SkillReal = Memory.ReadU16(cst.SKILLSPOS + (uint)(code * 2));
            SkillNorm = Memory.ReadU16(cst.SKILLSPOS + (uint)(code * 2) + cst.BSKILLDIST);
            SkillCap = Memory.ReadU16(cst.SKILLCAPS + (uint)(code * 2));
            SkillLock = Memory.ReadU8(cst.SKILLLOCK + (uint)code);
        }

        /// <summary>The pixel of the client window at (x, y), as the screen DC gives it.</summary>
        public uint GetPix(uint x, uint y)
        {
            IntPtr window = NativeMethods.ToHandle(selector.HWnd);
            IntPtr dc = NativeMethods.GetDC(window);
            try
            {
                return NativeMethods.GetPixel(dc, (int)x, (int)y);
            }
            finally
            {
                NativeMethods.ReleaseDC(window, dc);
            }
        }

        /// <summary>Posts each character of <paramref name="text"/> to the client window.</summary>
        public void Msg(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            IntPtr window = NativeMethods.ToHandle(selector.HWnd);
            for (int i = 0; i < text.Length; i++)
            {
                NativeMethods.PostMessage(
                    window, NativeMethods.WM_CHAR, (IntPtr)text[i], IntPtr.Zero);
            }
        }

        /// <summary>
        /// Walks toward (x, y) with the arrow keys until within <paramref name="accuracy"/> tiles or
        /// <paramref name="timeout"/> milliseconds pass. The key direction and the pauses between
        /// presses are the original's: closer steps are pressed more slowly, a character that stops
        /// getting closer is nudged sideways, and twenty nudges without progress end the walk.
        /// </summary>
        public bool Move(uint x, uint y, uint accuracy, uint timeout)
        {
            int[] directions =
            {
                NativeMethods.VK_PRIOR, NativeMethods.VK_RIGHT, NativeMethods.VK_NEXT,
                NativeMethods.VK_DOWN, NativeMethods.VK_END, NativeMethods.VK_LEFT,
                NativeMethods.VK_HOME, NativeMethods.VK_UP,
            };

            uint key = 0;
            bool near = false;
            int stuck = 0;
            uint sidesteps = 0;
            uint oldDistance = 99999;

            timeout--;
            uint started = unchecked((uint)Environment.TickCount);

            while (true)
            {
                if (unchecked((uint)Environment.TickCount) > unchecked(started + timeout))
                {
                    return false;
                }

                int dx = (int)x - variables.CharPosX;
                int dy = (int)y - variables.CharPosY;
                uint distance = (uint)Math.Abs(dy);
                if (Math.Abs(dx) > Math.Abs(dy))
                {
                    distance = (uint)Math.Abs(dx);
                }

                if (distance <= accuracy)
                {
                    if (accuracy > 1)
                    {
                        break;
                    }

                    if (near)
                    {
                        break;
                    }

                    if (delay != null && !delay(150))
                    {
                        return false;
                    }

                    near = true;
                    continue;
                }

                near = false;

                if (distance > 1)
                {
                    if (Math.Abs(dx) <= 1)
                    {
                        dx = 0;
                    }

                    if (Math.Abs(dy) <= 1)
                    {
                        dy = 0;
                    }
                }

                uint speed = 50;
                if (distance < 4)
                {
                    speed = 150;
                }

                if (distance < 2)
                {
                    speed = 300;
                }

                if (dx == 0 && dy < 0)
                {
                    key = 0;
                }

                if (dx > 0 && dy < 0)
                {
                    key = 1;
                }

                if (dx > 0 && dy == 0)
                {
                    key = 2;
                }

                if (dx > 0 && dy > 0)
                {
                    key = 3;
                }

                if (dx == 0 && dy > 0)
                {
                    key = 4;
                }

                if (dx < 0 && dy > 0)
                {
                    key = 5;
                }

                if (dx < 0 && dy == 0)
                {
                    key = 6;
                }

                if (dx < 0 && dy < 0)
                {
                    key = 7;
                }

                stuck++;
                if (distance < oldDistance)
                {
                    oldDistance = distance;
                    stuck = 0;
                    sidesteps = 0;
                }

                if (stuck > 20)
                {
                    key = unchecked((uint)((int)key + Random.Shared.Next(2) * 4 - 2)) % 8;
                    stuck = 15 - (int)(distance - oldDistance);
                    if (stuck < 5)
                    {
                        stuck = 5;
                    }

                    sidesteps += 2;
                    if (sidesteps > 20)
                    {
                        return false;
                    }

                    speed = 100;
                }

                IntPtr window = NativeMethods.ToHandle(selector.HWnd);
                for (uint press = 0; press < 1 + sidesteps; press++)
                {
                    NativeMethods.PostMessage(
                        window,
                        NativeMethods.WM_KEYDOWN,
                        (IntPtr)directions[key],
                        (IntPtr)((1 << 30) + 1));

                    if (delay != null && !delay(speed))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Clicks at client coordinates (x, y), <paramref name="count"/> times, with either button.
        /// The messages carry the client-relative lParam the original sent -- the window converts
        /// it, not the caller.
        /// </summary>
        public void Click(
            uint x, uint y, uint count = 1, bool left = true, bool down = true, bool up = true,
            bool fast = false, bool moveCursor = false)
        {
            uint point = (y << 16) + x;

            if (moveCursor)
            {
                NativeMethods.Point screen;
                screen.X = (int)x;
                screen.Y = (int)y;
                NativeMethods.ClientToScreen(NativeMethods.ToHandle(selector.HWnd), ref screen);
                NativeMethods.SetCursorPos(screen.X, screen.Y);
            }

            uint downMessage = left ? NativeMethods.WM_LBUTTONDOWN : NativeMethods.WM_RBUTTONDOWN;
            IntPtr window = NativeMethods.ToHandle(selector.HWnd);

            for (uint i = 0; i < count; i++)
            {
                if (!fast && delay != null && !delay(150))
                {
                    return;
                }

                if (down)
                {
                    NativeMethods.SendMessage(window, downMessage, IntPtr.Zero, (IntPtr)point);
                }

                if (up)
                {
                    NativeMethods.SendMessage(window, downMessage + 1, IntPtr.Zero, (IntPtr)point);
                }
            }
        }

        /// <summary>The virtual-key code of a key name, 0 when it is not one.</summary>
        public static uint GetVK(string key)
        {
            string[] names =
            {
                "F10", "F11", "F12", "ESC", "BACK", "TAB", "ENTER", "PAUSE", "CAPSLOCK", "SPACE",
                "PGUP", "PGDN", "END", "HOME", "LEFT", "RIGHT", "UP", "DOWN", "PRNSCR", "INSERT",
                "DELETE", "NUMLOCK", "SCROLLLOCK",
            };

            uint[] codes =
            {
                NativeMethods.VK_F10, NativeMethods.VK_F11, NativeMethods.VK_F12,
                NativeMethods.VK_ESCAPE, NativeMethods.VK_BACK, NativeMethods.VK_TAB,
                NativeMethods.VK_RETURN, NativeMethods.VK_PAUSE, NativeMethods.VK_CAPITAL,
                NativeMethods.VK_SPACE, NativeMethods.VK_PRIOR, NativeMethods.VK_NEXT,
                NativeMethods.VK_END, NativeMethods.VK_HOME, NativeMethods.VK_LEFT,
                NativeMethods.VK_RIGHT, NativeMethods.VK_UP, NativeMethods.VK_DOWN,
                NativeMethods.VK_SNAPSHOT, NativeMethods.VK_INSERT, NativeMethods.VK_DELETE,
                NativeMethods.VK_NUMLOCK, NativeMethods.VK_SCROLL,
            };

            key = (key ?? string.Empty).ToUpperInvariant();

            uint result = 0;
            if (key.Length == 1)
            {
                if ((key[0] >= 'A' && key[0] <= 'Z') || (key[0] >= '0' && key[0] <= '9'))
                {
                    result = key[0];
                }
            }

            if (key.Length == 2)
            {
                if (key[0] == 'F' && key[1] >= '1' && key[1] <= '9')
                {
                    result = NativeMethods.VK_F1 + (uint)(key[1] - '1');
                }
            }

            if (result == 0)
            {
                for (int i = 0; i < names.Length; i++)
                {
                    if (key == names[i])
                    {
                        result = codes[i];
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Sends one key. Without modifiers it is a posted key-down, as the original did (the
        /// client's own game window reacts to it). With Ctrl/Alt/Shift it raises the window and uses
        /// the keyboard events, holding down exactly the modifiers asked for and releasing them
        /// afterwards.
        /// </summary>
        public void Key(string key, bool ctrl, bool alt, bool shift)
        {
            uint vk = GetVK(key);
            if (vk == 0)
            {
                return;
            }

            IntPtr window = NativeMethods.ToHandle(selector.HWnd);

            if (!ctrl && !alt && !shift)
            {
                NativeMethods.PostMessage(window, NativeMethods.WM_KEYDOWN, (IntPtr)vk, IntPtr.Zero);
                return;
            }

            NativeMethods.ShowWindow(window, NativeMethods.SW_SHOW);
            NativeMethods.SetForegroundWindow(window);

            bool controlDown = NativeMethods.GetAsyncKeyState(NativeMethods.VK_CONTROL) < 0;
            bool altDown = NativeMethods.GetAsyncKeyState(NativeMethods.VK_MENU) < 0;
            bool shiftDown = NativeMethods.GetAsyncKeyState(NativeMethods.VK_SHIFT) < 0;

            if (ctrl != controlDown)
            {
                NativeMethods.keybd_event(
                    NativeMethods.VK_CONTROL, 0, (uint)(controlDown ? NativeMethods.KEYEVENTF_KEYUP : 0), UIntPtr.Zero);
            }

            if (alt != altDown)
            {
                NativeMethods.keybd_event(
                    NativeMethods.VK_MENU, 0, (uint)(altDown ? NativeMethods.KEYEVENTF_KEYUP : 0), UIntPtr.Zero);
            }

            if (shift != shiftDown)
            {
                NativeMethods.keybd_event(
                    NativeMethods.VK_SHIFT, 0, (uint)(shiftDown ? NativeMethods.KEYEVENTF_KEYUP : 0), UIntPtr.Zero);
            }

            NativeMethods.keybd_event((int)vk, 0, 0, UIntPtr.Zero);
            NativeMethods.keybd_event((int)vk, 0, NativeMethods.KEYEVENTF_KEYUP, UIntPtr.Zero);

            if (ctrl != controlDown)
            {
                NativeMethods.keybd_event(
                    NativeMethods.VK_CONTROL, 0, (uint)(ctrl ? NativeMethods.KEYEVENTF_KEYUP : 0), UIntPtr.Zero);
            }

            if (alt != altDown)
            {
                NativeMethods.keybd_event(
                    NativeMethods.VK_MENU, 0, (uint)(alt ? NativeMethods.KEYEVENTF_KEYUP : 0), UIntPtr.Zero);
            }

            if (shift != shiftDown)
            {
                NativeMethods.keybd_event(
                    NativeMethods.VK_SHIFT, 0, (uint)(shift ? NativeMethods.KEYEVENTF_KEYUP : 0), UIntPtr.Zero);
            }
        }

        /// <summary>The size of an object record the readers allocate; larger is a corrupt layout.</summary>
        private const int ObjectRecordSize = 1024;

        /// <summary>Releases the tile files and the world model.</summary>
        public void Dispose()
        {
            tile?.Dispose();
            tile = null;
            walkMap?.Dispose();
            walkMap = null;
        }
    }
}
