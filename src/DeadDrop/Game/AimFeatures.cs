using System;
using System.Collections.Generic;
using System.Reflection;
using ItemStatsSystem;
using UnityEngine;

namespace DeadDrop
{
    // Aim help and bullet effects. Everything here only touches bullets you fire.
    // It works through the game's own bullet settings: homing, direction, explosions.
    internal static class AimFeatures
    {
        public static Toggle Assist, Silent, Magic, VisibleOnly, Pierce, Crit, NoDrop, Explosive, TeleportShot, SizeShot, SpawnShot;
        public static Range AssistStrength, Radius, MagicStrength, AimAt, BlastRadius, BlastDamage, SizeScale, Element;
        public static Toggle SkipBosses, Instant, ShowCircle, MarkTarget;
        public static Range Priority, HitChance, LifeSteal;

        private static readonly List<CharacterMainControl> enemies = new List<CharacterMainControl>();
        private static float nextScan, nextEffect;

        // Bullets we changed, so effects run where they land and size goes back on reuse.
        private sealed class Shot { public bool Blast, Teleport, Spawn; }
        private static readonly Dictionary<Projectile, Shot> shots = new Dictionary<Projectile, Shot>();
        private static readonly Dictionary<Projectile, (float radius, Vector3 scale)> sized = new Dictionary<Projectile, (float, Vector3)>();
        private static FieldInfo deadField;

        private static readonly string[] elements = { "aim.el.off", "aim.el.fire", "aim.el.poison", "aim.el.electric", "aim.el.ice", "aim.el.space", "aim.el.ghost" };

        public static void Init()
        {
            Assist = T("aim.assist");
            Silent = T("aim.silent");
            Magic = T("aim.magic");
            VisibleOnly = T("aim.visible");
            Pierce = T("aim.pierce");
            Crit = T("aim.crit");
            NoDrop = T("aim.noDrop");
            Explosive = T("aim.explosive");
            TeleportShot = Tweaks.Toggle("aim.teleport", "world.teleport", _ => { });
            SizeShot = T("aim.size");
            SpawnShot = Tweaks.Toggle("aim.spawn", "aim.spawn", _ => { }, world: true);

            AssistStrength = Tweaks.Range("aim.assistStrength", "aim", 0.1f, 1f, 0.5f, Tweaks.Percent, _ => { });
            Radius = Tweaks.Range("aim.radius", "aim", 1f, 30f, 6f, v => Mathf.RoundToInt(v) + " m", _ => { }, whole: true);
            MagicStrength = Tweaks.Range("aim.magicStrength", "aim", 1f, 30f, 8f, v => Mathf.RoundToInt(v).ToString(), _ => { }, whole: true);
            AimAt = Tweaks.Range("aim.aimAt", "aim", 0f, 1f, 0f, v => L.T(v < 0.5f ? "aim.head" : "aim.body"), _ => { }, whole: true, choice: true);
            BlastRadius = Tweaks.Range("aim.blastRadius", "aim", 1f, 15f, 3f, v => Mathf.RoundToInt(v) + " m", _ => { }, whole: true);
            BlastDamage = Tweaks.Range("aim.blastDamage", "aim", 5f, 1000f, 60f, v => Mathf.RoundToInt(v).ToString(), _ => { }, whole: true);
            SizeScale = Tweaks.Range("aim.sizeScale", "aim", 1.5f, 10f, 3f, Tweaks.Times, _ => { });
            SkipBosses = T("aim.skipBosses");
            Instant = T("aim.instant");
            ShowCircle = T("aim.circle");
            MarkTarget = T("aim.mark");
            ShowCircle.Display = MarkTarget.Display = true;
            Priority = Tweaks.Range("aim.priority", "aim", 0f, 2f, 0f, v => L.T(v < 0.5f ? "aim.pri.cursor" : v < 1.5f ? "aim.pri.you" : "aim.pri.weak"), _ => { }, whole: true, choice: true);
            HitChance = Tweaks.Range("aim.hitChance", "aim", 0.05f, 1f, 1f, Tweaks.Percent, _ => { });
            LifeSteal = Tweaks.Range("aim.lifeSteal", "aim.lifeSteal", 0f, 1f, 0f, Tweaks.Percent, _ => { });
            Element = Tweaks.Range("aim.element", "aim", 0f, elements.Length - 1, 0f, v => L.T(elements[Mathf.Clamp(Mathf.RoundToInt(v), 0, elements.Length - 1)]), _ => { }, whole: true, choice: true);
        }

        private static Toggle T(string id) => Tweaks.Toggle(id, "aim", _ => { });

        public static void Patch()
        {
            var t = typeof(AimFeatures);
            const BindingFlags f = BindingFlags.NonPublic | BindingFlags.Static;
            deadField = Features.Member("Projectile", "dead") as FieldInfo;
            PlayerFeatures.Prefix("aim", "Projectile", "Init", t.GetMethod(nameof(InitPrefix), f));
            var update = Features.Method("Projectile", "Update");
            if (update != null) HarmonyHost.Postfix("aim", update, t.GetMethod(nameof(UpdatePostfix), f));
            var hurt = Features.Method("Health", "Hurt");
            if (hurt != null)
            {
                HarmonyHost.Prefix("aim.lifeSteal", hurt, t.GetMethod(nameof(HurtBefore), f));
                HarmonyHost.Postfix("aim.lifeSteal", hurt, t.GetMethod(nameof(HurtAfter), f));
            }
            var aim = Features.Method("InputManager", "SetAimInputUsingMouse");
            if (aim != null) HarmonyHost.Postfix("aim", aim, t.GetMethod(nameof(AimPostfix), f));
        }

        private static bool Usable => Features.On("aim") && Tweaks.Blocked("aim") == null && Player.Main != null;

        // ---- targets ----

        private static void Scan()
        {
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 0.5f;
            enemies.Clear();
            var main = Player.Main;
            if (main == null) return;
            foreach (var c in UnityEngine.Object.FindObjectsByType<CharacterMainControl>(FindObjectsSortMode.None))
            {
                if (c == null || c == main || c.Health == null || c.Health.IsDead) continue;
                if (Team.IsEnemy(main.Team, c.Team)) enemies.Add(c);
            }
        }

        // Everyone you can fight, refreshed twice a second. Shared; callers must not change it.
        public static List<CharacterMainControl> Enemies()
        {
            Scan();
            return enemies;
        }

        public static Vector3 PointOn(CharacterMainControl c)
        {
            if (AimAt.Value < 0.5f && c.characterModel != null && c.characterModel.HelmatSocket != null) return c.characterModel.HelmatSocket.position;
            return c.transform.position + Vector3.up * 1f;
        }

        // The enemy closest to where you aim, within the radius.
        private static CharacterMainControl Best(Vector3 aim, Vector3 from)
        {
            Scan();
            CharacterMainControl best = null;
            float bestD = Radius.Value;
            int walls = Duckov.Utilities.GameplayDataSettings.Layers.wallLayerMask;
            int mode = Mathf.RoundToInt(Priority.Value);
            float bestScore = float.MaxValue;
            Vector3 me = Player.Main != null ? Player.Main.transform.position : from;
            foreach (var c in enemies)
            {
                if (c == null || c.Health == null || c.Health.IsDead) continue;
                if (SkipBosses.On && c.isBossCharacter) continue;
                Vector3 p = c.transform.position;
                float d = new Vector2(p.x - aim.x, p.z - aim.z).magnitude;
                if (d >= bestD) continue; // always within the radius of the cursor
                // Lower is better: distance to the cursor, distance to you, or health left.
                float score = mode == 0 ? d : mode == 1 ? Vector3.Distance(me, p) : c.Health.CurrentHealth;
                if (score >= bestScore) continue;
                if (VisibleOnly.On && Physics.Linecast(from, PointOn(c), walls, QueryTriggerInteraction.Ignore)) continue;
                best = c;
                bestScore = score;
            }
            return best;
        }

        // The enemy the aim help would pick right now, for the side panel.
        public static CharacterMainControl Current()
        {
            var main = Player.Main;
            if (main == null || !Features.On("aim")) return null;
            try { return Best(AimPoint(), main.transform.position + Vector3.up); }
            catch (Exception) { return null; }
        }

        private static Vector3 AimPoint()
        {
            try { return LevelManager.Instance.InputManager.InputAimPoint; }
            catch (Exception) { return Player.Main.transform.position + Player.Main.CurrentAimDirection * 5f; }
        }

        // ---- patches ----

        // Pulls your aim toward the nearest enemy to the cursor. The cursor itself does not move.
        private static void AimPostfix(InputManager __instance)
        {
            if (!Assist.On || !Usable) return;
            try
            {
                var main = Player.Main;
                if (LevelManager.Instance.ControllingCharacter != main) return;
                var gun = main.GetGun();
                if (gun == null) return;
                Vector3 cursor = __instance.InputAimPoint;
                var target = Best(cursor, gun.muzzle != null ? gun.muzzle.position : main.transform.position + Vector3.up);
                if (target == null) return;
                main.SetAimPoint(Vector3.Lerp(cursor, PointOn(target), AssistStrength.Value));
            }
            catch (Exception) { }
        }

        private static void InitPrefix(Projectile __instance, ref ProjectileContext _context)
        {
            try
            {
                // Pooled bullets are reused, so size always goes back first.
                if (sized.Count > 0 && sized.TryGetValue(__instance, out var was))
                {
                    __instance.radius = was.radius;
                    __instance.transform.localScale = was.scale;
                    sized.Remove(__instance);
                }
                if (shots.Count > 0) shots.Remove(__instance);

                var from = _context.fromCharacter;
                if (from == null || !from.IsMainCharacter || !Usable) return;
                Change(__instance, ref _context);
            }
            catch (Exception ex) { Guard.Failed("aim.bullet", ex); }
        }

        private static void Change(Projectile p, ref ProjectileContext c)
        {
            if (Instant.On) c.speed = Mathf.Max(c.speed, 600f);
            if ((Silent.On || Magic.On) && UnityEngine.Random.value <= HitChance.Value)
            {
                var target = Best(AimPoint(), p.transform.position);
                if (target != null)
                {
                    if (Silent.On)
                    {
                        c.direction = (PointOn(target) - p.transform.position).normalized;
                        c.ignoreHalfObsticle = true;
                    }
                    // The game's own homing. It needs the head socket to steer to.
                    if (Magic.On && target.characterModel != null && target.characterModel.HelmatSocket != null)
                    {
                        c.traceTarget = target;
                        c.traceAbility = MagicStrength.Value;
                    }
                }
            }
            if (Pierce.On) c.penetrate = 99;
            if (Crit.On) c.critRate = 1f;
            if (NoDrop.On) c.gravity = 0f;

            int el = Mathf.RoundToInt(Element.Value);
            if (el > 0)
            {
                c.element_Physics = c.element_Fire = c.element_Poison = c.element_Electricity = c.element_Ice = c.element_Space = c.element_Ghost = 0f;
                switch (el)
                {
                    case 1: c.element_Fire = 1f; break;
                    case 2: c.element_Poison = 1f; break;
                    case 3: c.element_Electricity = 1f; break;
                    case 4: c.element_Ice = 1f; break;
                    case 5: c.element_Space = 1f; break;
                    case 6: c.element_Ghost = 1f; break;
                }
            }

            if (SizeShot.On)
            {
                sized[p] = (p.radius, p.transform.localScale);
                p.radius *= SizeScale.Value;
                p.transform.localScale = p.transform.localScale * SizeScale.Value;
            }

            bool teleport = TeleportShot.On && Tweaks.Blocked("world.teleport") == null;
            bool spawn = SpawnShot.On && Tweaks.Blocked("aim.spawn") == null && Tweaks.Blocked("items.spawn") == null && ItemsPage.Picked > 0;
            if (Explosive.On || teleport || spawn)
                shots[p] = new Shot { Blast = Explosive.On, Teleport = teleport, Spawn = spawn };
        }

        // Runs the landing effects once the bullet stops.
        private static void UpdatePostfix(Projectile __instance)
        {
            if (shots.Count == 0 || deadField == null) return;
            try
            {
                if (!shots.TryGetValue(__instance, out Shot s) || !(bool)deadField.GetValue(__instance)) return;
                shots.Remove(__instance);
                Land(s, __instance.transform.position, __instance.context.fromWeaponItemID);
            }
            catch (Exception ex) { Guard.Failed("aim.landing", ex); }
        }

        private static void Land(Shot s, Vector3 at, int weapon)
        {
            var main = Player.Main;
            if (main == null) return;
            if (s.Blast)
            {
                var info = new DamageInfo(main) { damageValue = BlastDamage.Value, fromWeaponItemID = weapon };
                LevelManager.Instance.ExplosionManager.CreateExplosion(at, BlastRadius.Value, info, ExplosionFxTypes.normal, 1f, false);
            }
            // Shotguns fire many pellets; only the first one per shot teleports or spawns.
            if (Time.unscaledTime < nextEffect) return;
            if (!s.Teleport && !s.Spawn) return;
            nextEffect = Time.unscaledTime + 0.1f;
            if (s.Teleport)
            {
                Vector3 back = (main.transform.position - at);
                back.y = 0f;
                WorldFeatures.Teleport(at + back.normalized * 0.6f, "where the shot landed");
            }
            if (s.Spawn)
            {
                Item item = ItemAssetsCollection.InstantiateSync(ItemsPage.Picked);
                if (item != null) item.Drop(at + Vector3.up * 0.3f, true, Vector3.up, 30f);
            }
        }

        // ---- life steal ----

        // Health before the hit, to heal by what the hit took. Hits do not nest, so one slot is enough.
        private static Health hitTarget;
        private static float hitBefore;

        private static void HurtBefore(Health __instance, DamageInfo damageInfo)
        {
            hitTarget = null;
            try
            {
                if (LifeSteal.Value <= 0f || __instance == null || __instance.IsMainCharacterHealth) return;
                var from = damageInfo.fromCharacter;
                if (from == null || !from.IsMainCharacter || Tweaks.Blocked("aim.lifeSteal") != null) return;
                hitTarget = __instance;
                hitBefore = __instance.CurrentHealth;
            }
            catch (Exception ex) { Guard.Failed("aim.lifeSteal", ex); }
        }

        private static void HurtAfter(Health __instance)
        {
            try
            {
                if (hitTarget == null || !ReferenceEquals(__instance, hitTarget)) return;
                hitTarget = null;
                float taken = hitBefore - Mathf.Max(0f, __instance.CurrentHealth);
                var me = Player.Main;
                if (taken > 0f && me != null && me.Health != null) me.Health.AddHealth(taken * LifeSteal.Value);
            }
            catch (Exception ex) { Guard.Failed("aim.lifeSteal", ex); }
        }

        // ---- overlay: target circle and target mark ----

        private static GameObject overlay;
        private static RectTransform circle, mark, squadMark;

        public static void Tick()
        {
            bool own = (ShowCircle.On || MarkTarget.On) && Usable;
            CharacterMainControl squad = SquadTargets.Marked;
            bool want = (own || squad != null) && !Menu.IsOpen;
            if (!want)
            {
                if (overlay != null && overlay.activeSelf) overlay.SetActive(false);
                return;
            }
            Camera cam = LevelManager.Instance?.GameCamera?.renderCamera;
            if (cam == null) return;
            if (overlay == null) BuildOverlay();
            if (!overlay.activeSelf) overlay.SetActive(true);
            var canvas = overlay.GetComponent<Canvas>();
            float scale = canvas.scaleFactor > 0 ? canvas.scaleFactor : 1f;

            Vector3 aim = AimPoint();
            bool circleOn = false;
            if (own && ShowCircle.On)
            {
                Vector3 c0 = cam.WorldToScreenPoint(aim), c1 = cam.WorldToScreenPoint(aim + cam.transform.right * Radius.Value);
                if (c0.z > 0 && c1.z > 0)
                {
                    float r = Vector2.Distance(c0, c1) / scale;
                    circle.anchoredPosition = new Vector2(c0.x, c0.y) / scale;
                    circle.sizeDelta = Vector2.one * r * 2f;
                    circleOn = true;
                }
            }
            if (circle.gameObject.activeSelf != circleOn) circle.gameObject.SetActive(circleOn);

            bool markOn = false;
            if (own && MarkTarget.On)
            {
                var t = Current();
                if (t != null) markOn = Put(mark, cam, PointOn(t), scale);
            }
            if (mark.gameObject.activeSelf != markOn) mark.gameObject.SetActive(markOn);

            bool squadOn = squad != null && Put(squadMark, cam, squad.transform.position + Vector3.up, scale);
            if (squadMark.gameObject.activeSelf != squadOn) squadMark.gameObject.SetActive(squadOn);
        }

        // False when the point is behind the camera.
        private static bool Put(RectTransform ring, Camera cam, Vector3 at, float scale)
        {
            Vector3 sp = cam.WorldToScreenPoint(at);
            if (sp.z <= 0) return false;
            ring.anchoredPosition = new Vector2(sp.x, sp.y) / scale;
            return true;
        }

        private static void BuildOverlay()
        {
            overlay = new GameObject("DeadDropAim");
            UnityEngine.Object.DontDestroyOnLoad(overlay);
            var c = overlay.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 31980;
            var scaler = overlay.AddComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            circle = Ring("Circle", new Color(0.53f, 0.83f, 1f, 0.45f));
            mark = Ring("Mark", new Color(0.93f, 0.42f, 0.33f, 0.95f));
            mark.sizeDelta = new Vector2(34, 34);
            squadMark = Ring("Squad", new Color(0.93f, 0.42f, 0.33f, 0.95f));
            squadMark.sizeDelta = new Vector2(84, 84);
        }

        private static RectTransform Ring(string name, Color color)
        {
            var img = Ui.Node(name, overlay.transform).gameObject.AddComponent<UnityEngine.UI.Image>();
            img.sprite = Sprites.Ring;
            img.color = color;
            img.raycastTarget = false;
            var r = img.rectTransform;
            r.anchorMin = r.anchorMax = Vector2.zero;
            r.pivot = new Vector2(0.5f, 0.5f);
            return r;
        }

        public static void Destroy()
        {
            if (overlay != null) UnityEngine.Object.DestroyImmediate(overlay);
            overlay = null;
        }
    }
}
