using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;

namespace Beijing.HanoiMvp
{
    /// <summary>
    /// Pure rule + shortest-path helpers for the N-disk / 3-peg Tower of Hanoi MVP.
    /// Pegs: 0 = 赤霄马柱（起点）, 1 = 瑞羊柱（目标）, 2 = 青骢马柱（辅助/暂存）.
    /// Stacks are stored bottom -> top. Disk ids: 1 (smallest) .. N (largest).
    /// Difficulty tiers: 4 = 简单, 5 = 困难, 6 = 挑战, 7 = 极限.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class HanoiRules
    {
        public const int PegCount = 3;
        public const int StartPeg = 0;
        public const int GoalPeg = 1;
        public const int AuxPeg = 2;
        public const int MinDisks = 4;
        public const int MaxDisks = 7;

        // ---- current difficulty (set once before a round via SetDifficulty)
        public static int DiskCount = 4;
        public static int MinMoves = 15;
        public static float TimeLimitSeconds = 150f;

        public static readonly string[] PegNames = { "赤霄马柱", "瑞羊柱", "青骢马柱" };
        public static readonly string[] PegShort = { "A 赤霄马", "B 瑞羊", "C 青骢马" };

        // Names for the largest possible disk count (7); smaller difficulties reuse the tail.
        public static readonly string[] DiskNames =
        {
            "", "1 号齿环（最小）", "2 号齿环", "3 号齿环", "4 号齿环", "5 号齿环", "6 号齿环", "7 号齿环（最大）"
        };

        /// <summary>Sets the difficulty. disks must be in [MinDisks, MaxDisks].</summary>
        public static void SetDifficulty(int disks)
        {
            disks = Math.Clamp(disks, MinDisks, MaxDisks);
            DiskCount = disks;
            MinMoves = (1 << disks) - 1; // 2^N - 1
            TimeLimitSeconds = DifficultyTimeLimit(disks);
        }

        /// <summary>Time limit (seconds) per difficulty — generous but not trivial.</summary>
        public static float DifficultyTimeLimit(int disks)
        {
            switch (disks)
            {
                case 4: return 150f;  // 简单：15 步，约 10 s/步
                case 5: return 210f;  // 困难：31 步
                case 6: return 300f;  // 挑战：63 步
                case 7: return 420f;  // 极限：127 步
                default: return 180f;
            }
        }

        public static string DifficultyName(int disks)
        {
            switch (disks)
            {
                case 4: return "简单";
                case 5: return "困难";
                case 6: return "挑战";
                case 7: return "极限";
                default: return "简单";
            }
        }

        public struct Move
        {
            public int Disk;
            public int From;
            public int To;
            public int RemainingMoves; // shortest remaining moves before this move is made

            public override string ToString()
            {
                return Disk + " 号齿环：" + PegNames[From] + " → " + PegNames[To] + "（剩余 " + RemainingMoves + " 步）";
            }
        }

        public static List<int>[] CreateInitialStacks()
        {
            var a = new List<int>();
            for (int d = DiskCount; d >= 1; d--) a.Add(d);
            return new[]
            {
                a,
                new List<int>(),
                new List<int>()
            };
        }

        public static bool IsSolved(IList<int>[] pegs)
        {
            if (pegs == null || pegs.Length != PegCount) return false;
            if (pegs[StartPeg].Count != 0 || pegs[AuxPeg].Count != 0) return false;
            var goal = pegs[GoalPeg];
            if (goal.Count != DiskCount) return false;
            for (int i = 0; i < DiskCount; i++)
            {
                if (goal[i] != DiskCount - i) return false;
            }
            return true;
        }

        /// <summary>Largest disk forbidden on top of any smaller disk.</summary>
        public static bool CanPlace(int disk, IList<int> destination)
        {
            if (disk < 1 || disk > DiskCount) return false;
            return destination.Count == 0 || disk < destination[destination.Count - 1];
        }

        public static int FindDiskPeg(IList<int>[] pegs, int disk)
        {
            for (int p = 0; p < PegCount; p++)
            {
                if (pegs[p].Contains(disk)) return p;
            }
            return -1;
        }

        private static int EncodePositions(int[] pos)
        {
            int code = 0, factor = 1;
            for (int d = 1; d <= DiskCount; d++)
            {
                code += pos[d] * factor;
                factor *= PegCount;
            }
            return code;
        }

        private static int[] PositionsFromStacks(IList<int>[] pegs)
        {
            var pos = new int[DiskCount + 1];
            for (int p = 0; p < PegCount; p++)
            {
                for (int i = 0; i < pegs[p].Count; i++)
                {
                    int d = pegs[p][i];
                    if (d >= 1 && d <= DiskCount) pos[d] = p;
                }
            }
            return pos;
        }

        /// <summary>
        /// Finds one shortest next move from any legal state to the goal state using BFS over the
        /// 3^N states (N ≤ 7 → ≤ 2187 states). Returns false if the state is malformed or already solved.
        /// </summary>
        public static bool TryGetNextMove(IList<int>[] pegs, out Move move)
        {
            move = default(Move);
            if (pegs == null || pegs.Length != PegCount) return false;
            if (IsSolved(pegs)) return false;

            int[] startPos = PositionsFromStacks(pegs);
            // Validate the supplied stacks are a legal Hanoi state (each peg sorted largest -> smallest).
            for (int p = 0; p < PegCount; p++)
            {
                for (int i = 1; i < pegs[p].Count; i++)
                {
                    if (pegs[p][i - 1] <= pegs[p][i]) return false;
                }
            }

            int goalPosCode = 0;
            for (int d = 1; d <= DiskCount; d++) goalPosCode += GoalPeg * Pow3(d - 1);

            int startCode = EncodePositions(startPos);
            var parentCode = new Dictionary<int, int>();
            var parentMove = new Dictionary<int, Move>();
            var queue = new Queue<int>();
            queue.Enqueue(startCode);
            parentCode[startCode] = -1;
            int found = -1;
            int distance = 0;

            while (queue.Count > 0 && found < 0)
            {
                int count = queue.Count;
                distance++;
                for (int qi = 0; qi < count; qi++)
                {
                    int code = queue.Dequeue();
                    int[] pos = DecodePositions(code);

                    // Top disk on each peg = the smallest disk id assigned to it.
                    for (int from = 0; from < PegCount; from++)
                    {
                        int topFrom = 0;
                        for (int d = 1; d <= DiskCount; d++)
                        {
                            if (pos[d] == from) { topFrom = d; break; }
                        }
                        if (topFrom == 0) continue;

                        for (int to = 0; to < PegCount; to++)
                        {
                            if (to == from) continue;
                            int topTo = 0;
                            for (int d = 1; d <= DiskCount; d++)
                            {
                                if (pos[d] == to) { topTo = d; break; }
                            }
                            if (topTo != 0 && topFrom > topTo) continue;

                            int[] next = (int[])pos.Clone();
                            next[topFrom] = to;
                            int nextCode = EncodePositions(next);
                            if (parentCode.ContainsKey(nextCode)) continue;

                            parentCode[nextCode] = code;
                            parentMove[nextCode] = new Move { Disk = topFrom, From = from, To = to, RemainingMoves = distance };
                            if (nextCode == goalPosCode)
                            {
                                found = nextCode;
                                break;
                            }
                            queue.Enqueue(nextCode);
                        }
                        if (found >= 0) break;
                    }
                    if (found >= 0) break;
                }
            }

            if (found < 0) return false;

            // Walk back from goal to start; the first move is the one whose parent is startCode.
            int cur = found;
            Move first = parentMove[cur];
            int guard = 0;
            while (parentCode[cur] != startCode && parentCode[cur] != -1 && guard++ < 400)
            {
                cur = parentCode[cur];
                first = parentMove[cur];
            }
            if (parentCode[cur] != startCode) return false;
            first.RemainingMoves = parentMove[found].RemainingMoves;
            move = first;
            return true;
        }

        private static int Pow3(int exp)
        {
            int r = 1;
            for (int i = 0; i < exp; i++) r *= 3;
            return r;
        }

        private static int[] DecodePositions(int code)
        {
            var pos = new int[DiskCount + 1];
            for (int d = 1; d <= DiskCount; d++)
            {
                pos[d] = code % PegCount;
                code /= PegCount;
            }
            return pos;
        }

        /// <summary>Applies a move to stacks after checking the two placement rules. Used by tests.</summary>
        public static bool TryApplyMove(IList<int>[] pegs, int disk, int from, int to)
        {
            if (pegs == null || from < 0 || from >= PegCount || to < 0 || to >= PegCount || from == to) return false;
            var src = pegs[from];
            if (src.Count == 0 || src[src.Count - 1] != disk) return false;
            if (!CanPlace(disk, pegs[to])) return false;
            src.RemoveAt(src.Count - 1);
            pegs[to].Add(disk);
            return true;
        }

        /// <summary>Rating used by the result panel. Keep in sync with Docs/VR汉诺塔夺宝游戏设计文档.md §2.5.</summary>
        public static int EvaluateRank(float elapsedSeconds, int violations, out string rankName, out string note)
        {
            float t = TimeLimitSeconds;
            float t1 = t * 0.5f;   // 3-star threshold: within half the limit
            float t2 = t * 0.75f;  // 2-star threshold: within three-quarters
            if (violations == 0 && elapsedSeconds <= t1)
            {
                rankName = "天工";
                note = "三星天工：无违规、用时不超过 " + (int)Math.Round(t1) + " 秒。";
                return 3;
            }
            if (violations <= 2 && elapsedSeconds <= t2)
            {
                rankName = "巧手";
                note = "二星巧手：违规不超过 2 次、用时不超过 " + (int)Math.Round(t2) + " 秒。";
                return 2;
            }
            rankName = "入门";
            note = "一星入门：在时限内完成，不削减解锁与夺宝奖励。";
            return 1;
        }

        /// <summary>Exhaustive self-test across all 3^N legal states. Returns true when all invariants hold.</summary>
        public static bool SelfTest(out string report)
        {
            var lines = new List<string>();
            bool ok = true;

            int totalStates = Pow3(DiskCount);

            var stacks = CreateInitialStacks();
            Move first;
            if (!TryGetNextMove(stacks, out first) || first.RemainingMoves != MinMoves)
            {
                ok = false;
                lines.Add("FAIL initial distance expected " + MinMoves + ", got " + first.RemainingMoves);
            }

            int solvedStates = 0;
            for (int code = 0; code < totalStates; code++)
            {
                int[] pos = DecodePositions(code);
                var pegs = new[] { new List<int>(), new List<int>(), new List<int>() };
                for (int d = DiskCount; d >= 1; d--) pegs[pos[d]].Add(d); // largest at bottom

                if (IsSolved(pegs))
                {
                    Move dummy;
                    if (TryGetNextMove(pegs, out dummy))
                    {
                        ok = false;
                        lines.Add("FAIL solved state should not offer a move: " + code);
                    }
                    solvedStates++;
                    continue;
                }

                if (!TryGetNextMove(pegs, out first))
                {
                    ok = false;
                    lines.Add("FAIL no next move for state " + code);
                    continue;
                }
                int expected = first.RemainingMoves;
                if (expected < 1)
                {
                    ok = false;
                    lines.Add("FAIL invalid distance for state " + code);
                    continue;
                }
                int moves = 0;
                while (!IsSolved(pegs))
                {
                    Move mv;
                    if (!TryGetNextMove(pegs, out mv))
                    {
                        ok = false;
                        lines.Add("FAIL solver stuck at state " + code);
                        break;
                    }
                    if (mv.RemainingMoves != expected - moves)
                    {
                        ok = false;
                        lines.Add("FAIL distance mismatch state " + code + " step " + moves + " got " + mv.RemainingMoves + " expected " + (expected - moves));
                        break;
                    }
                    if (!TryApplyMove(pegs, mv.Disk, mv.From, mv.To))
                    {
                        ok = false;
                        lines.Add("FAIL illegal solver move from state " + code + ": " + mv);
                        break;
                    }
                    moves++;
                    if (moves > 400) { ok = false; lines.Add("FAIL loop guard state " + code); break; }
                }
                if (IsSolved(pegs) && moves == expected) solvedStates++;
                else if (IsSolved(pegs))
                {
                    ok = false;
                    lines.Add("FAIL solved in " + moves + " expected " + expected + " from state " + code);
                }
            }
            if (solvedStates != totalStates)
            {
                ok = false;
                lines.Add("FAIL states verified = " + solvedStates + " expected " + totalStates);
            }
            lines.Add("Solver states verified: " + solvedStates + "/" + totalStates + ", initial shortest path: " + MinMoves);
            report = string.Join("\n", lines.ToArray());
            return ok;
        }
    }
}
