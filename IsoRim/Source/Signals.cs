using System;
using System.Collections;
using System.Runtime.CompilerServices;
using IsoRim;
using SuperDestroyer;
using UnityEngine;
using Verse;
using SD = SuperDestroyer.Effects;
using Ball = SuperDestroyer.Thing_SDSignalBall;

namespace SEAF.PatriotIsoRim
{
    // Limit the Super Destroyer hooks to exosuit calls and balls actually
    // launched from its roof. Keep SD's collision path, pose clock and orders.
    internal static class Signals
    {
        private sealed class Release { internal float height; }
        private static readonly ConditionalWeakTable<Ball, Release> launches = new();

        internal static void Mounted(Ball __1)
        {
            if (!Bridge.Supports("beacons") || __1 == null) return;
            try { launches.GetOrCreateValue(__1).height = Bridge.FX.SocketHeight(); }
            catch (Exception e) { Bridge.Disable("beacons", e); }
        }

        // SD persists the projectile and call, but the launch callback only
        // runs at release. Recover a mounted origin after reload if the owner
        // is still seated in a Patriot. Never assume an on-foot throw is ours.
        private static class Seats
        {
            internal static readonly Func<object, IDictionary> Fleet = Stock.Read<IDictionary>(Stock.Scene, "fleet");
            internal static readonly Func<Thing, Pawn> Pilot = Stock.Bind<Func<Thing, Pawn>>(Stock.Scene, "Occupant");
        }

        private static Release Recover(Ball ball, CallRecord call)
        {
            if (call?.owner == null || call.owner.Spawned || call.map != ball.Map ||
                !Bridge.Supports("resumed launch")) return null;
            try
            {
                foreach (DictionaryEntry entry in Seats.Fleet(null))
                {
                    if (entry.Key is not Thing hull || !hull.Spawned || hull.Map != ball.Map ||
                        Seats.Pilot(hull) != call.owner) continue;
                    var mount = launches.GetOrCreateValue(ball);
                    mount.height = Bridge.FX.SocketHeight(entry.Value);
                    return mount;
                }
            }
            catch (Exception e) { Bridge.Disable("resumed launch", e); }
            return null;
        }

        internal static bool Flight(Ball __instance)
        {
            if (!Bridge.Active || !Bridge.Supports("beacons")) return true;
            try
            {
                if (!launches.TryGetValue(__instance, out var mount))
                {
                    var call = SDService.Registry?.GetCall(__instance.callId);
                    mount = Recover(__instance, call);
                    if (mount == null && !ExoCalls.Is(call)) return true;
                }
                Bridge.FX.Toss(__instance, mount?.height);
                return false;
            }
            catch (Exception e) { Bridge.Disable("beacons", e); return true; }
        }

        internal static bool Column(CallRecord __0, Map __1)
        {
            if (!Bridge.Active || !Bridge.Supports("beacons") || __1 != Find.CurrentMap) return true;
            try
            {
                if (!ExoCalls.Is(__0)) return true;
                if (__0.emissionCursor < 2 && SD.BeaconVisible(__0, __1)) Bridge.FX.Beacon(__0);
                // The Patriot's DrawDelivery postfix still submits the free-fall mesh.
                return false;
            }
            catch (Exception e) { Bridge.Disable("beacons", e); return true; }
        }

        // Correct just the anchor passed to the existing label layout. A
        // simultaneous unrelated call must keep its own position and icon.
        internal static void Label(ref Vector2 __0, string __1)
        {
            if (!Bridge.Active || !Bridge.Supports("beacons") || SDService.Registry == null) return;
            try
            {
                foreach (var call in SDService.Registry.calls)
                {
                    if (!ExoCalls.Is(call) || call.map != Find.CurrentMap ||
                        !string.Equals(__1, StratagemDef.For(call.kind)?.label, StringComparison.OrdinalIgnoreCase)) continue;
                    var at = call.beacon.ToVector3Shifted();
                    var old = Find.Camera.WorldToScreenPoint(at + Vector3.forward * 2);
                    var scale = new Vector2((float)UI.screenWidth / Screen.width, (float)UI.screenHeight / Screen.height);
                    var stock = new Vector2(old.x * scale.x, (Screen.height - old.y) * scale.y);
                    if ((__0 - stock).sqrMagnitude > .01f) continue;
                    var screen = Api.WorldToScreen(at.WithY(2f));
                    __0 = new Vector2(screen.x * scale.x, (Screen.height - screen.y) * scale.y);
                    break;
                }
            }
            catch (Exception e) { Bridge.Disable("beacons", e); }
        }
    }

    internal sealed partial class Effects
    {
        private readonly Material[] tumbling = new Material[16], deployed = new Material[8];
        private Material lens;

        internal float SocketHeight(object driver = null)
        {
            driver ??= caller(null);
            return driver == null ? 2.2f : Cards.Point(Vector3.zero, signal(Stock.Pose(driver))).y;
        }

        private static Material Artwork(string path)
        {
            var texture = ContentFinder<Texture2D>.Get(path, false);
            if (texture == null) throw new InvalidOperationException("Missing beacon texture " + path);
            return Cards.Surface(texture);
        }

        internal void Toss(Ball ball, float? height)
        {
            int tick = SDService.Tick;
            float t = Mathf.Clamp01((tick - ball.flightStart) / (float)Math.Max(1, ball.flightTicks));
            var p = Vector3.Lerp(ball.origin, ball.destination, t);
            p.y = Ball.PathHeight(ball.origin, ball.destination, t, ball.landingOnRoof);
            if (height.HasValue)
                p.y += (height.Value - Ball.PathHeight(ball.origin, ball.destination, 0, ball.landingOnRoof)) * (1 - t);
            var spin = ball.TumbleAtTick(tick);
            void Frame(int id, float alpha)
            {
                var material = tumbling[id] ??= Artwork(Ball.FlightFramePath(id));
                cards.Stamp(material, p, cards.Up, SD.BeaconSpriteSize, SD.BeaconSpriteSize, Color.white, alpha);
            }
            Frame(spin.frameIndex, 1f - spin.blend);
            Frame(spin.nextFrame, spin.blend);
        }

        internal void Beacon(CallRecord call)
        {
            float sample = SD.BeaconOpening(call, SDService.Tick) * 7;
            int i = Mathf.FloorToInt(sample);
            var p = call.beacon.ToVector3Shifted().WithY(.215f);
            void Pose(int id, float opacity)
            {
                var material = deployed[id] ??= Artwork(SD.BeaconPosePath(id));
                cards.Stamp(material, p, cards.Up, SD.BeaconSpriteSize, SD.BeaconSpriteSize, Color.white, opacity);
            }
            Pose(i, 1f - (sample - i));
            if (i < 7) { Pose(i + 1, sample - i); return; }
            var color = SD.BeaconColor(call.kind);
            cards.Stamp(lens ??= Artwork("Things/BallLens"), p - cards.Look * .002f, cards.Up,
                SD.BeaconSpriteSize, SD.BeaconSpriteSize, color, 1);
            var source = p + cards.Up * .038f;
            float pulse = .9f + .1f * Mathf.Sin(SDService.Tick * .15f);
            cards.Halo(source, 1.12f, color, pulse);
            var top = source + Vector3.up * SD.BeaconBeamHeight;
            cards.Line(source, top, .21f * pulse, color, .23f);
            cards.Line(source, top, .105f * pulse, color, .83f);
            cards.Line(source, top, .036f, Color.white, .9f);
        }
    }
}
