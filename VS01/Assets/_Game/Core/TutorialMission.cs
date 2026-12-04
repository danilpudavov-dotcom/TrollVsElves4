using System.Linq;
using UnityEngine;

namespace Vs01
{
    public sealed class TutorialMission
    {
        private readonly MatchSimulation match;
        private readonly Vector2 start;
        private readonly int practiceTarget;
        private BuildingState wall;
        private double damagedHealth, previousGold, previousExperience;
        public Role Role { get; }
        public int Step { get; private set; }
        public bool Complete => Step == 9;

        public TutorialMission(MatchSimulation match, Role role)
        {
            this.match = match;
            Role = role;
            practiceTarget = match.PrepareTutorial(role);
            start = match.ActiveHero.Position;
        }

        public void Update()
        {
            if (Complete) return;
            if (Step == 0)
            {
                if (Vector2.Distance(start, match.ActiveHero.Position) >= 1.5f) Step++;
                return;
            }

            if (Role == Role.Troll)
            {
                var ready = Step switch
                {
                    1 => match.PreferredTarget == practiceTarget && match.Troll.Earned > 0,
                    2 => match.Troll.Earned > previousGold,
                    3 => match.TrollExperience > previousExperience,
                    4 => match.SkillLevel(TrollAbility.Crush) + match.SkillLevel(TrollAbility.Quake) +
                        match.SkillLevel(TrollAbility.Fury) > 0,
                    5 => match.CooldownUntil(TrollAbility.Crush) > 0 ||
                        match.CooldownUntil(TrollAbility.Quake) > 0 || match.CooldownUntil(TrollAbility.Fury) > 0,
                    6 => match.Inventory.Any(item => item != null),
                    7 => wall.Ruin || match.FindBuilding(wall.Id) == null,
                    _ => match.Result == Outcome.TrollDestroyedHall
                };
                if (!ready) return;
                Step++;
                if (Step == 2 || Step == 3)
                {
                    previousGold = match.Troll.Earned;
                    previousExperience = match.TrollExperience;
                    var mine = match.FindBuilding(practiceTarget);
                    if (mine.Hp < mine.MaxHp * .25) mine.Hp = mine.MaxHp;
                }
                if (Step == 7) wall = match.PrepareTutorialWall();
                if (Step == 8) match.OpenTutorialHall();
                return;
            }

            var owned = match.Buildings.Where(b => b.OwnerId == match.ActivePlayerId && !b.Ruin &&
                b.Complete(match.Elapsed));
            var tower = owned.FirstOrDefault(b => b.Kind == BuildingKind.Archer || b.Kind == BuildingKind.Ice ||
                b.Kind == BuildingKind.Magic);
            bool done = Step switch
            {
                1 => match.ActiveElf.BaseId > 0,
                2 => owned.Any(b => b.Kind == BuildingKind.Mine),
                3 => owned.Any(b => b.Kind == BuildingKind.Wall),
                4 => tower != null,
                5 => owned.Any(b => b.Level >= 2),
                6 => wall != null && match.RepairTarget == wall.Id && wall.Hp > damagedHealth,
                7 => tower != null && match.OwnedWorkerCount > 0,
                _ => !match.Troll.Alive
            };
            if (!done) return;
            Step++;
            if (Step == 6)
            {
                wall = owned.FirstOrDefault(b => b.Kind == BuildingKind.Wall);
                if (wall == null) { Step--; return; }
                damagedHealth = wall.Hp = wall.MaxHp * .65;
            }
            if (Step == 8) match.BeginTutorialAttack(tower);
        }
    }

    public sealed partial class MatchSimulation
    {
        internal int PrepareTutorial(Role role)
        {
            if (role == Role.Elf)
            {
                tutorialElf = true;
                Elf.Position = Map.PlotById(4).Gate + Vector2.right * 2;
                Elf.Gold = 900;
                return NoTarget;
            }

            tutorialTroll = true;
            var target = AddBuilding(ActiveElf, BuildingKind.Mine, FreeSlot(ActiveElf, BuildingKind.Mine),
                new Vector2Int(0, -6));
            target.MaxHp *= 3;
            target.Hp = target.MaxHp;
            Troll.Position = new Vector2(1, -22);
            Troll.Gold = 700;
            // Keep the focus on experience from damage and spend an available training point afterwards.
            SkillPoints = 1;
            SelectPlayer(ActivePlayerId, TrollId);
            return target.Id;
        }

        internal void OpenTutorialHall() => tutorialHallAvailable = true;

        internal BuildingState PrepareTutorialWall()
        {
            var trainingWall = AddBuilding(ActiveElf, BuildingKind.Wall, FreeSlot(ActiveElf, BuildingKind.Wall), WallCell);
            trainingWall.Hp = trainingWall.MaxHp * .25;
            ActiveElf.Hall.Hp = ActiveElf.Hall.MaxHp * .25;
            return trainingWall;
        }

        internal void BeginTutorialAttack(BuildingState tower)
        {
            // Place the attacker on a legal approach within tower range. The normal combat tick resolves damage.
            var center = tower.Area.center;
            for (float radius = 3; radius <= tower.Definition.range; radius++)
            for (int direction = 0; direction < 16; direction++)
            {
                float angle = direction * Mathf.PI / 8;
                var point = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                if (!Map.PermanentSpace(point, balance.Hero(Role.Troll).radius) ||
                    Buildings.Any(b => !b.Ruin && Arena.Distance(point, b.Area) < balance.Hero(Role.Troll).radius)) continue;
                Troll.Position = point;
                Troll.Hp = tower.TowerDamage * 1.8;
                Troll.MoveOrder = (center - point).normalized;
                return;
            }
        }
    }
}
