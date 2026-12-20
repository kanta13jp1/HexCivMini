using System;
using System.Collections.Generic;

namespace HexCivMini.Core
{
    public readonly struct HexCoord : IEquatable<HexCoord>
    {
        public readonly int Q;
        public readonly int R;

        public HexCoord(int q, int r)
        {
            Q = q;
            R = r;
        }

        private static readonly HexCoord[] Directions =
        {
            new HexCoord(1, 0),
            new HexCoord(1, -1),
            new HexCoord(0, -1),
            new HexCoord(-1, 0),
            new HexCoord(-1, 1),
            new HexCoord(0, 1),
        };

        public IEnumerable<HexCoord> Neighbors()
        {
            for (int i = 0; i < Directions.Length; i++)
            {
                yield return new HexCoord(Q + Directions[i].Q, R + Directions[i].R);
            }
        }

        public static int Distance(HexCoord a, HexCoord b)
        {
            int dq = a.Q - b.Q;
            int dr = a.R - b.R;
            int ds = (-a.Q - a.R) - (-b.Q - b.R);
            return (Math.Abs(dq) + Math.Abs(dr) + Math.Abs(ds)) / 2;
        }

        public bool Equals(HexCoord other) => Q == other.Q && R == other.R;
        public override bool Equals(object obj) => obj is HexCoord other && Equals(other);
        public override int GetHashCode() => (Q * 397) ^ R;
        public static bool operator ==(HexCoord a, HexCoord b) => a.Equals(b);
        public static bool operator !=(HexCoord a, HexCoord b) => !a.Equals(b);
        public override string ToString() => $"({Q},{R})";
    }

    public enum TileType
    {
        Plains = 0,
        Forest = 1,
        Hill = 2,
        Water = 3,
        Mountain = 4,
        Citadel = 5,
    }

    public enum Faction
    {
        Player = 0,
        Enemy = 1,
    }

    public enum UnitKind
    {
        Sword = 0,
        Archer = 1,
        Cavalry = 2,
    }

    public enum GameOutcome
    {
        Ongoing = 0,
        Victory = 1,
        Defeat = 2,
    }

    public sealed class TileState
    {
        public HexCoord Coord;
        public TileType Type;
        public bool CitadelCaptured;

        public bool IsPassable => Type != TileType.Water && Type != TileType.Mountain;
        public int DefenseBonus => (Type == TileType.Forest || Type == TileType.Hill || Type == TileType.Citadel) ? 1 : 0;
    }

    public sealed class UnitState
    {
        public int Id;
        public Faction Faction;
        public UnitKind Kind;
        public HexCoord Pos;
        public int Hp;
        public int MaxHp;
        public int Atk;
        public int Mov;
        public int Rng;
        public bool HasMoved;
        public bool HasActed;

        public bool IsAlive => Hp > 0;

        public static UnitState Create(int id, Faction faction, UnitKind kind, HexCoord pos)
        {
            switch (kind)
            {
                case UnitKind.Archer:
                    return new UnitState { Id = id, Faction = faction, Kind = kind, Pos = pos, Hp = 7, MaxHp = 7, Atk = 3, Mov = 2, Rng = 2 };
                case UnitKind.Cavalry:
                    return new UnitState { Id = id, Faction = faction, Kind = kind, Pos = pos, Hp = 9, MaxHp = 9, Atk = 4, Mov = 3, Rng = 1 };
                default:
                    return new UnitState { Id = id, Faction = faction, Kind = kind, Pos = pos, Hp = 10, MaxHp = 10, Atk = 4, Mov = 2, Rng = 1 };
            }
        }
    }

    public sealed class CombatResult
    {
        public int AttackerId;
        public int DefenderId;
        public int DamageToDefender;
        public int CounterDamage;
        public bool DefenderDefeated;
        public bool AttackerDefeated;
        public bool CapturedCitadel;
    }

    public sealed class StageDefinition
    {
        public string Name;
        public int MaxTurns;
        public int Cols;
        public int Rows;
        public List<(HexCoord Coord, TileType Type)> Tiles = new List<(HexCoord, TileType)>();
        public List<(Faction Faction, UnitKind Kind, HexCoord Pos)> Units = new List<(Faction, UnitKind, HexCoord)>();
    }

    public sealed class SiegeGameEngine
    {
        public const string FullGameUrl =
            "https://my-web-app-b67f4.web.app/shop/hexciv?utm_source=itch_io&utm_campaign=hexciv_mini_webgl";

        public readonly Dictionary<HexCoord, TileState> Tiles = new Dictionary<HexCoord, TileState>();
        public readonly List<UnitState> Units = new List<UnitState>();

        public int StageIndex { get; private set; }
        public string StageName { get; private set; } = string.Empty;
        public int CurrentTurn { get; private set; }
        public int MaxTurns { get; private set; }
        public GameOutcome Outcome { get; private set; }
        public string LastEventMessage { get; private set; } = string.Empty;

        private int _undoUnitId = -1;
        private HexCoord _undoFromPos;
        public bool CanUndoMove => Outcome == GameOutcome.Ongoing && _undoUnitId != -1;

        private void ClearUndo()
        {
            _undoUnitId = -1;
        }

        public static HexCoord OffsetToAxial(int col, int row)
        {
            int q = col - (row - (row & 1)) / 2;
            return new HexCoord(q, row);
        }

        public static int StageCount => 5;

        public static StageDefinition GetStageDefinition(int index)
        {
            if (index == 0)
            {
                var s = new StageDefinition { Name = "River Crossing", MaxTurns = 8, Cols = 7, Rows = 5 };
                for (int r = 0; r < s.Rows; r++)
                {
                    for (int c = 0; c < s.Cols; c++)
                    {
                        var h = OffsetToAxial(c, r);
                        var t = TileType.Plains;
                        if (c == 3 && (r == 0 || r == 1 || r == 3 || r == 4)) t = TileType.Water;
                        else if ((c == 2 && r == 2) || (c == 4 && r == 1)) t = TileType.Forest;
                        else if ((c == 4 && r == 3) || (c == 5 && r == 1)) t = TileType.Hill;
                        else if (c == 6 && r == 2) t = TileType.Citadel;
                        s.Tiles.Add((h, t));
                    }
                }
                s.Units.Add((Faction.Player, UnitKind.Sword, OffsetToAxial(1, 2)));
                s.Units.Add((Faction.Player, UnitKind.Cavalry, OffsetToAxial(1, 1)));
                s.Units.Add((Faction.Player, UnitKind.Archer, OffsetToAxial(0, 2)));
                s.Units.Add((Faction.Enemy, UnitKind.Sword, OffsetToAxial(5, 2)));
                s.Units.Add((Faction.Enemy, UnitKind.Archer, OffsetToAxial(5, 3)));
                s.Units.Add((Faction.Enemy, UnitKind.Sword, OffsetToAxial(6, 2)));
                return s;
            }

            if (index == 1)
            {
                var s = new StageDefinition { Name = "Twin Citadels", MaxTurns = 10, Cols = 7, Rows = 5 };
                for (int r = 0; r < s.Rows; r++)
                {
                    for (int c = 0; c < s.Cols; c++)
                    {
                        var h = OffsetToAxial(c, r);
                        var t = TileType.Plains;
                        if (c == 3 && r == 2) t = TileType.Mountain;
                        else if (c == 2 && (r == 0 || r == 4)) t = TileType.Water;
                        else if ((c == 2 && r == 2) || (c == 4 && r == 1) || (c == 4 && r == 3)) t = TileType.Forest;
                        else if (c == 5 && r == 2) t = TileType.Hill;
                        else if (c == 6 && (r == 1 || r == 3)) t = TileType.Citadel;
                        s.Tiles.Add((h, t));
                    }
                }
                s.Units.Add((Faction.Player, UnitKind.Sword, OffsetToAxial(1, 1)));
                s.Units.Add((Faction.Player, UnitKind.Sword, OffsetToAxial(1, 3)));
                s.Units.Add((Faction.Player, UnitKind.Cavalry, OffsetToAxial(0, 2)));
                s.Units.Add((Faction.Player, UnitKind.Archer, OffsetToAxial(0, 1)));
                s.Units.Add((Faction.Enemy, UnitKind.Sword, OffsetToAxial(5, 1)));
                s.Units.Add((Faction.Enemy, UnitKind.Sword, OffsetToAxial(5, 3)));
                s.Units.Add((Faction.Enemy, UnitKind.Archer, OffsetToAxial(6, 2)));
                s.Units.Add((Faction.Enemy, UnitKind.Cavalry, OffsetToAxial(4, 2)));
                return s;
            }

            if (index == 2)
            {
                var s3 = new StageDefinition { Name = "Siege of Uruk", MaxTurns = 10, Cols = 7, Rows = 5 };
                for (int r = 0; r < s3.Rows; r++)
                {
                    for (int c = 0; c < s3.Cols; c++)
                    {
                        var h = OffsetToAxial(c, r);
                        var t = TileType.Plains;
                        if ((c == 3 && r == 0) || (c == 3 && r == 4)) t = TileType.Mountain;
                        else if (c == 2 && r == 2) t = TileType.Water;
                        else if ((c == 3 && r == 1) || (c == 3 && r == 3) || (c == 5 && r == 2)) t = TileType.Hill;
                        else if ((c == 4 && r == 0) || (c == 4 && r == 4)) t = TileType.Forest;
                        else if ((c == 6 && r == 0) || (c == 6 && r == 3)) t = TileType.Citadel;
                        s3.Tiles.Add((h, t));
                    }
                }
                s3.Units.Add((Faction.Player, UnitKind.Sword, OffsetToAxial(1, 1)));
                s3.Units.Add((Faction.Player, UnitKind.Cavalry, OffsetToAxial(1, 3)));
                s3.Units.Add((Faction.Player, UnitKind.Archer, OffsetToAxial(0, 1)));
                s3.Units.Add((Faction.Player, UnitKind.Archer, OffsetToAxial(0, 3)));
                s3.Units.Add((Faction.Enemy, UnitKind.Sword, OffsetToAxial(5, 0)));
                s3.Units.Add((Faction.Enemy, UnitKind.Sword, OffsetToAxial(5, 3)));
                s3.Units.Add((Faction.Enemy, UnitKind.Cavalry, OffsetToAxial(4, 2)));
                s3.Units.Add((Faction.Enemy, UnitKind.Archer, OffsetToAxial(6, 1)));
                s3.Units.Add((Faction.Enemy, UnitKind.Sword, OffsetToAxial(6, 3)));
                return s3;
            }

            if (index == 3)
            {
                var s4 = new StageDefinition { Name = "Iron Pass", MaxTurns = 10, Cols = 7, Rows = 5 };
                for (int r = 0; r < s4.Rows; r++)
                {
                    for (int c = 0; c < s4.Cols; c++)
                    {
                        var h = OffsetToAxial(c, r);
                        var t = TileType.Plains;
                        if ((c == 3 && r == 1) || (c == 3 && r == 3)) t = TileType.Mountain;
                        else if (c == 2 && (r == 0 || r == 4)) t = TileType.Water;
                        else if (c == 3 && r == 2) t = TileType.Forest;
                        else if ((c == 4 && r == 0) || (c == 4 && r == 4) || (c == 5 && r == 1) || (c == 5 && r == 3)) t = TileType.Hill;
                        else if ((c == 6 && r == 1) || (c == 6 && r == 3)) t = TileType.Citadel;
                        s4.Tiles.Add((h, t));
                    }
                }
                s4.Units.Add((Faction.Player, UnitKind.Sword, OffsetToAxial(1, 1)));
                s4.Units.Add((Faction.Player, UnitKind.Sword, OffsetToAxial(1, 3)));
                s4.Units.Add((Faction.Player, UnitKind.Cavalry, OffsetToAxial(1, 2)));
                s4.Units.Add((Faction.Player, UnitKind.Archer, OffsetToAxial(0, 2)));
                s4.Units.Add((Faction.Player, UnitKind.Archer, OffsetToAxial(0, 3)));
                s4.Units.Add((Faction.Enemy, UnitKind.Sword, OffsetToAxial(5, 1)));
                s4.Units.Add((Faction.Enemy, UnitKind.Sword, OffsetToAxial(5, 3)));
                s4.Units.Add((Faction.Enemy, UnitKind.Cavalry, OffsetToAxial(4, 2)));
                s4.Units.Add((Faction.Enemy, UnitKind.Archer, OffsetToAxial(6, 2)));
                s4.Units.Add((Faction.Enemy, UnitKind.Sword, OffsetToAxial(6, 1)));
                s4.Units.Add((Faction.Enemy, UnitKind.Sword, OffsetToAxial(6, 3)));
                return s4;
            }

            var s5 = new StageDefinition { Name = "Sun Bastion", MaxTurns = 10, Cols = 7, Rows = 5 };
            for (int r = 0; r < s5.Rows; r++)
            {
                for (int c = 0; c < s5.Cols; c++)
                {
                    var h = OffsetToAxial(c, r);
                    var t = TileType.Plains;
                    if ((c == 3 && r == 0) || (c == 3 && r == 4)) t = TileType.Mountain;
                    else if (c == 2 && r == 2) t = TileType.Water;
                    else if ((c == 2 && r == 1) || (c == 2 && r == 3) || (c == 4 && r == 2)) t = TileType.Forest;
                    else if ((c == 3 && r == 2) || (c == 4 && r == 1) || (c == 4 && r == 3) || (c == 5 && r == 2)) t = TileType.Hill;
                    else if ((c == 6 && r == 0) || (c == 6 && r == 4)) t = TileType.Citadel;
                    s5.Tiles.Add((h, t));
                }
            }
            s5.Units.Add((Faction.Player, UnitKind.Sword, OffsetToAxial(1, 0)));
            s5.Units.Add((Faction.Player, UnitKind.Sword, OffsetToAxial(1, 4)));
            s5.Units.Add((Faction.Player, UnitKind.Cavalry, OffsetToAxial(1, 2)));
            s5.Units.Add((Faction.Player, UnitKind.Archer, OffsetToAxial(0, 1)));
            s5.Units.Add((Faction.Player, UnitKind.Archer, OffsetToAxial(0, 3)));
            s5.Units.Add((Faction.Enemy, UnitKind.Sword, OffsetToAxial(5, 0)));
            s5.Units.Add((Faction.Enemy, UnitKind.Sword, OffsetToAxial(5, 4)));
            s5.Units.Add((Faction.Enemy, UnitKind.Cavalry, OffsetToAxial(4, 2)));
            s5.Units.Add((Faction.Enemy, UnitKind.Archer, OffsetToAxial(5, 2)));
            s5.Units.Add((Faction.Enemy, UnitKind.Sword, OffsetToAxial(6, 1)));
            s5.Units.Add((Faction.Enemy, UnitKind.Sword, OffsetToAxial(6, 3)));
            return s5;
        }

        public void LoadStage(int stageIndex)
        {
            int clamped = ((stageIndex % StageCount) + StageCount) % StageCount;
            StageIndex = clamped;
            var def = GetStageDefinition(clamped);
            StageName = def.Name;
            MaxTurns = def.MaxTurns;
            CurrentTurn = 1;
            Outcome = GameOutcome.Ongoing;
            ClearUndo();
            Tiles.Clear();
            Units.Clear();

            foreach (var t in def.Tiles)
            {
                Tiles[t.Coord] = new TileState { Coord = t.Coord, Type = t.Type, CitadelCaptured = false };
            }

            int nextId = 1;
            foreach (var u in def.Units)
            {
                Units.Add(UnitState.Create(nextId++, u.Faction, u.Kind, u.Pos));
            }
            LastEventMessage = $"Stage {StageIndex + 1}: {StageName} started.";
        }

        public void ResetStage() => LoadStage(StageIndex);

        public UnitState GetUnitById(int id)
        {
            for (int i = 0; i < Units.Count; i++)
            {
                if (Units[i].Id == id && Units[i].IsAlive) return Units[i];
            }
            return null;
        }

        public UnitState GetUnitAt(HexCoord coord)
        {
            for (int i = 0; i < Units.Count; i++)
            {
                if (Units[i].IsAlive && Units[i].Pos == coord) return Units[i];
            }
            return null;
        }

        public (int captured, int total) GetCitadelProgress()
        {
            int cap = 0;
            int tot = 0;
            foreach (var kv in Tiles)
            {
                if (kv.Value.Type == TileType.Citadel)
                {
                    tot++;
                    if (kv.Value.CitadelCaptured) cap++;
                }
            }
            return (cap, tot);
        }

        public int CountAlive(Faction faction)
        {
            int n = 0;
            for (int i = 0; i < Units.Count; i++)
            {
                if (Units[i].IsAlive && Units[i].Faction == faction) n++;
            }
            return n;
        }

        public List<HexCoord> GetReachableTiles(int unitId)
        {
            var result = new List<HexCoord>();
            if (Outcome != GameOutcome.Ongoing) return result;
            var unit = GetUnitById(unitId);
            if (unit == null || unit.HasMoved || unit.HasActed) return result;

            var dist = new Dictionary<HexCoord, int> { [unit.Pos] = 0 };
            var queue = new Queue<HexCoord>();
            queue.Enqueue(unit.Pos);

            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                int curD = dist[cur];
                if (curD >= unit.Mov) continue;

                foreach (var nb in cur.Neighbors())
                {
                    if (!Tiles.TryGetValue(nb, out var tile) || !tile.IsPassable) continue;
                    var occupant = GetUnitAt(nb);
                    if (occupant != null) continue;
                    int nextD = curD + 1;
                    if (!dist.TryGetValue(nb, out int prevD) || nextD < prevD)
                    {
                        dist[nb] = nextD;
                        queue.Enqueue(nb);
                        result.Add(nb);
                    }
                }
            }
            return result;
        }

        public List<int> GetAttackableUnitIds(int unitId)
        {
            var result = new List<int>();
            if (Outcome != GameOutcome.Ongoing) return result;
            var unit = GetUnitById(unitId);
            if (unit == null || unit.HasActed) return result;

            for (int i = 0; i < Units.Count; i++)
            {
                var target = Units[i];
                if (!target.IsAlive || target.Faction == unit.Faction) continue;
                int d = HexCoord.Distance(unit.Pos, target.Pos);
                if (d >= 1 && d <= unit.Rng)
                {
                    result.Add(target.Id);
                }
            }
            return result;
        }

        public bool TryMoveUnit(int unitId, HexCoord dest, out bool capturedCitadel)
        {
            capturedCitadel = false;
            if (Outcome != GameOutcome.Ongoing) return false;
            var unit = GetUnitById(unitId);
            if (unit == null || unit.HasMoved || unit.HasActed) return false;
            var reachable = GetReachableTiles(unitId);
            if (!reachable.Contains(dest)) return false;

            HexCoord fromPos = unit.Pos;
            unit.Pos = dest;
            unit.HasMoved = true;

            if (unit.Faction == Faction.Player && Tiles.TryGetValue(dest, out var tile) && tile.Type == TileType.Citadel && !tile.CitadelCaptured)
            {
                tile.CitadelCaptured = true;
                capturedCitadel = true;
                LastEventMessage = $"{unit.Kind} captured a Golden Citadel!";
            }
            else
            {
                LastEventMessage = $"{unit.Faction} {unit.Kind} moved to {dest}.";
            }

            EvaluateOutcome(afterPlayerTurnEnd: false);
            if (!capturedCitadel && Outcome == GameOutcome.Ongoing && unit.Faction == Faction.Player)
            {
                _undoUnitId = unit.Id;
                _undoFromPos = fromPos;
            }
            else
            {
                ClearUndo();
            }
            return true;
        }

        public bool UndoLastMove()
        {
            if (!CanUndoMove) return false;
            var unit = GetUnitById(_undoUnitId);
            if (unit == null || !unit.HasMoved || unit.HasActed || GetUnitAt(_undoFromPos) != null)
            {
                ClearUndo();
                return false;
            }
            unit.Pos = _undoFromPos;
            unit.HasMoved = false;
            ClearUndo();
            LastEventMessage = $"Undid {unit.Kind} move to {_undoFromPos}.";
            return true;
        }

        public CombatResult PreviewCombat(int attackerId, int defenderId)
        {
            if (Outcome != GameOutcome.Ongoing) return null;
            var atk = GetUnitById(attackerId);
            var def = GetUnitById(defenderId);
            if (atk == null || def == null || atk.Faction == def.Faction || atk.HasActed) return null;

            int dist = HexCoord.Distance(atk.Pos, def.Pos);
            if (dist < 1 || dist > atk.Rng) return null;

            int defTerrain = Tiles.TryGetValue(def.Pos, out var defTile) ? defTile.DefenseBonus : 0;
            int dmg = Math.Max(1, atk.Atk - defTerrain);
            int defRemainingHp = Math.Max(0, def.Hp - dmg);
            bool defDefeated = defRemainingHp <= 0;

            int counterDmg = 0;
            bool atkDefeated = false;
            if (!defDefeated && dist <= def.Rng)
            {
                int atkTerrain = Tiles.TryGetValue(atk.Pos, out var atkTile) ? atkTile.DefenseBonus : 0;
                counterDmg = Math.Max(1, (def.Atk - 1) - atkTerrain);
                atkDefeated = Math.Max(0, atk.Hp - counterDmg) <= 0;
            }

            bool captured = defDefeated && !atkDefeated && atk.Rng == 1
                && atk.Faction == Faction.Player
                && Tiles.TryGetValue(def.Pos, out var capTile)
                && capTile.Type == TileType.Citadel
                && !capTile.CitadelCaptured;

            return new CombatResult
            {
                AttackerId = attackerId,
                DefenderId = defenderId,
                DamageToDefender = dmg,
                CounterDamage = counterDmg,
                DefenderDefeated = defDefeated,
                AttackerDefeated = atkDefeated,
                CapturedCitadel = captured,
            };
        }

        public CombatResult TryAttack(int attackerId, int defenderId)
        {
            var preview = PreviewCombat(attackerId, defenderId);
            if (preview == null) return null;
            ClearUndo();

            var atk = GetUnitById(attackerId);
            var def = GetUnitById(defenderId);
            def.Hp = Math.Max(0, def.Hp - preview.DamageToDefender);
            atk.HasActed = true;
            atk.HasMoved = true;

            if (preview.CounterDamage > 0)
            {
                atk.Hp = Math.Max(0, atk.Hp - preview.CounterDamage);
            }

            if (preview.DefenderDefeated && !preview.AttackerDefeated && atk.Rng == 1)
            {
                var advanceCoord = def.Pos;
                atk.Pos = advanceCoord;
                if (preview.CapturedCitadel && Tiles.TryGetValue(advanceCoord, out var capTile))
                {
                    capTile.CitadelCaptured = true;
                }
            }

            LastEventMessage = preview.CapturedCitadel
                ? $"{atk.Kind} defeated {def.Kind} and captured the Citadel!"
                : $"{atk.Faction} {atk.Kind} dealt {preview.DamageToDefender} dmg to {def.Kind}" + (preview.CounterDamage > 0 ? $" (counter {preview.CounterDamage})." : ".");

            EvaluateOutcome(afterPlayerTurnEnd: false);
            return preview;
        }

        public List<CombatResult> EndPlayerTurn()
        {
            var aiCombats = new List<CombatResult>();
            if (Outcome != GameOutcome.Ongoing) return aiCombats;
            ClearUndo();

            var enemies = new List<UnitState>();
            for (int i = 0; i < Units.Count; i++)
            {
                if (Units[i].IsAlive && Units[i].Faction == Faction.Enemy)
                {
                    Units[i].HasMoved = false;
                    Units[i].HasActed = false;
                    enemies.Add(Units[i]);
                }
            }

            for (int i = 0; i < enemies.Count; i++)
            {
                var enemy = enemies[i];
                if (!enemy.IsAlive || Outcome != GameOutcome.Ongoing) continue;

                var targetNow = PickBestTargetInRange(enemy);
                if (targetNow != null)
                {
                    var res = TryAttack(enemy.Id, targetNow.Id);
                    if (res != null) aiCombats.Add(res);
                    continue;
                }

                var moveDest = PickBestAiMove(enemy);
                if (moveDest.HasValue)
                {
                    TryMoveUnit(enemy.Id, moveDest.Value, out _);
                }

                if (Outcome == GameOutcome.Ongoing && enemy.IsAlive)
                {
                    var targetAfter = PickBestTargetInRange(enemy);
                    if (targetAfter != null)
                    {
                        var res = TryAttack(enemy.Id, targetAfter.Id);
                        if (res != null) aiCombats.Add(res);
                    }
                }
            }

            if (Outcome == GameOutcome.Ongoing)
            {
                CurrentTurn++;
                for (int i = 0; i < Units.Count; i++)
                {
                    if (Units[i].IsAlive && Units[i].Faction == Faction.Player)
                    {
                        Units[i].HasMoved = false;
                        Units[i].HasActed = false;
                    }
                }
                EvaluateOutcome(afterPlayerTurnEnd: true);
                if (Outcome == GameOutcome.Ongoing)
                {
                    LastEventMessage = $"Turn {CurrentTurn}/{MaxTurns} - Your move.";
                }
            }

            return aiCombats;
        }

        private UnitState PickBestTargetInRange(UnitState actor)
        {
            UnitState best = null;
            var ids = GetAttackableUnitIds(actor.Id);
            for (int i = 0; i < ids.Count; i++)
            {
                var candidate = GetUnitById(ids[i]);
                if (candidate == null) continue;
                if (best == null || candidate.Hp < best.Hp || (candidate.Hp == best.Hp && candidate.Id < best.Id))
                {
                    best = candidate;
                }
            }
            return best;
        }

        private HexCoord? PickBestAiMove(UnitState enemy)
        {
            var reachable = GetReachableTiles(enemy.Id);
            if (reachable.Count == 0) return null;

            HexCoord? bestCoord = null;
            int bestScore = int.MaxValue;

            for (int i = 0; i < reachable.Count; i++)
            {
                var cand = reachable[i];
                int minTargetDist = int.MaxValue;
                bool canAttackFromHere = false;

                for (int u = 0; u < Units.Count; u++)
                {
                    var p = Units[u];
                    if (!p.IsAlive || p.Faction != Faction.Player) continue;
                    int d = HexCoord.Distance(cand, p.Pos);
                    if (d < minTargetDist) minTargetDist = d;
                    if (d >= 1 && d <= enemy.Rng) canAttackFromHere = true;
                }

                int score = minTargetDist * 10 - (canAttackFromHere ? 25 : 0);
                if (Tiles.TryGetValue(cand, out var tile))
                {
                    score -= tile.DefenseBonus * 2;
                }
                if (score < bestScore)
                {
                    bestScore = score;
                    bestCoord = cand;
                }
            }

            return bestCoord;
        }

        private void EvaluateOutcome(bool afterPlayerTurnEnd)
        {
            var (cap, tot) = GetCitadelProgress();
            int playerAlive = CountAlive(Faction.Player);
            int enemyAlive = CountAlive(Faction.Enemy);

            if ((tot > 0 && cap >= tot) || enemyAlive == 0)
            {
                Outcome = GameOutcome.Victory;
                LastEventMessage = $"Victory! Score: {ComputeScore()}";
                return;
            }
            if (playerAlive == 0 || (afterPlayerTurnEnd && CurrentTurn > MaxTurns))
            {
                Outcome = GameOutcome.Defeat;
                LastEventMessage = playerAlive == 0 ? "Defeat - All your units fell." : "Defeat - Turn limit exceeded.";
            }
        }

        public int ComputeScore()
        {
            if (Outcome != GameOutcome.Victory) return 0;
            int remaining = Math.Max(0, MaxTurns - CurrentTurn + 1);
            int hpSum = 0;
            for (int i = 0; i < Units.Count; i++)
            {
                if (Units[i].IsAlive && Units[i].Faction == Faction.Player)
                {
                    hpSum += Units[i].Hp;
                }
            }
            return remaining * 150 + hpSum * 20;
        }
    }
}
