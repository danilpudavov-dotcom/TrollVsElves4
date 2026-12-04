using System.Collections.Generic;
using UnityEngine;

namespace Vs01
{
    internal enum GameCue
    {
        Confirm, Strike, Arrow, Crush, Quake, Fury, UnderAttack, Critical, Fall, Return, Victory, Defeat
    }

    internal sealed class InterfaceAudio : MonoBehaviour
    {
        private static InterfaceAudio current;
        private readonly Dictionary<string, AudioClip> clips = new();
        private AudioSource music, ui, combat, signal;
        private double nextClick, nextCombat, nextWarning;
        private int clickVariant, combatVariant;
        private bool lastWarningCritical;
        private HeroState observedHero;
        private bool wasAlive;
        private double health, observedTime, observedStrike;
        private const float NearbyTower = 15f;

        private void Awake()
        {
            current = this;
            music = AddSource("Музыка", 120);
            ui = AddSource("Интерфейс", 64);
            combat = AddSource("Ближний бой", 128);
            signal = AddSource("Игровые сигналы", 48);
            if (FindFirstObjectByType<AudioListener>() == null) gameObject.AddComponent<AudioListener>();
            ApplyVolumes();
        }

        private AudioSource AddSource(string title, int priority)
        {
            var obj = new GameObject(title);
            obj.transform.SetParent(transform, false);
            var source = obj.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.priority = priority;
            source.dopplerLevel = 0;
            return source;
        }

        private void OnDestroy()
        {
            if (current == this) current = null;
        }

        internal static void ApplyVolumes()
        {
            if (current == null) return;
            current.music.volume = UiPreferences.Music;
            current.ui.volume = UiPreferences.Ui;
            current.combat.volume = UiPreferences.Effects * .68f;
            current.signal.volume = UiPreferences.Effects;
        }

        internal void StartMenuMusic()
        {
            music.clip = Clip("MenuHarp");
            music.loop = true;
            if (music.clip != null) music.Play();
        }

        internal static void Click()
        {
            if (current == null || current.signal.isPlaying || Time.unscaledTimeAsDouble < current.nextClick) return;
            current.nextClick = Time.unscaledTimeAsDouble + .12;
            current.Play(current.ui, "UiTap", (++current.clickVariant % 3 - 1) * .035f + 1);
        }

        internal static void Alert(bool critical)
        {
            if (current == null) return;
            double now = Time.unscaledTimeAsDouble;
            bool escalation = critical && !current.lastWarningCritical && now >= current.nextWarning - 4;
            if (now < current.nextWarning && !escalation) return;
            current.nextWarning = now + 5;
            current.lastWarningCritical = critical;
            current.Play(current.signal, critical ? nameof(GameCue.Critical) : nameof(GameCue.UnderAttack));
        }

        internal static void PlayCue(GameCue cue)
        {
            if (current == null) return;
            if (cue == GameCue.Confirm && current.signal.isPlaying) return;
            if (cue == GameCue.Confirm) current.ui.Stop();
            current.Play(current.signal, cue.ToString());
            current.nextCombat = Time.unscaledTimeAsDouble + .32;
        }

        internal static void Observe(MatchSimulation match)
        {
            if (current != null) current.ObserveMatch(match);
        }

        private void ObserveMatch(MatchSimulation match)
        {
            var hero = match.ActiveHero;
            if (observedHero != hero || match.Elapsed < observedTime)
            {
                observedHero = hero;
                wasAlive = hero.Alive;
                health = hero.Hp;
                observedTime = match.Elapsed;
                observedStrike = match.LastTrollStrikeAt;
                return;
            }

            if (hero.Alive != wasAlive && !(match.ActiveRole == Role.Elf && match.ActiveElf.Eliminated))
                PlayCue(hero.Alive ? GameCue.Return : GameCue.Fall);
            else if (!signal.isPlaying && Time.unscaledTimeAsDouble >= nextCombat &&
                match.Result == Outcome.Playing && hero.Alive && match.Elapsed > observedTime)
            {
                if ((match.ActiveRole == Role.Troll && match.LastTrollStrikeAt > observedStrike) ||
                    (match.ActiveRole == Role.Elf && health > hero.Hp))
                    PlayCombat(GameCue.Strike);
                else if ((match.ActiveRole == Role.Troll && health > hero.Hp) || HeardFriendlyTower(match, hero))
                    PlayCombat(GameCue.Arrow);
            }

            wasAlive = hero.Alive;
            health = hero.Hp;
            observedTime = match.Elapsed;
            observedStrike = match.LastTrollStrikeAt;
        }

        private bool HeardFriendlyTower(MatchSimulation match, HeroState hero)
        {
            if (match.ActiveRole != Role.Elf) return false;
            foreach (var building in match.Buildings)
            {
                if (building.Ruin || building.Definition.damage <= 0 ||
                    building.LastShotAt <= observedTime + .00001) continue;
                if ((building.Area.center - hero.Position).sqrMagnitude <= NearbyTower * NearbyTower) return true;
            }
            return false;
        }

        private void PlayCombat(GameCue cue)
        {
            nextCombat = Time.unscaledTimeAsDouble + .35;
            Play(combat, cue.ToString(), (++combatVariant % 3 - 1) * .055f + 1);
        }

        private AudioClip Clip(string name)
        {
            if (!clips.TryGetValue(name, out var clip))
            {
                clip = Resources.Load<AudioClip>("Audio/" + name);
                clips[name] = clip;
            }
            return clip;
        }

        private void Play(AudioSource source, string name, float pitch = 1)
        {
            if (source.volume <= 0) return;
            var clip = Clip(name);
            if (clip == null) return;
            source.clip = clip;
            source.pitch = pitch;
            source.Play();
        }
    }
}
