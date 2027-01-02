using System;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using UnityEngine;
using Vehicles;

namespace Patriot {
    // Map input gets here only after windows, buttons, tabs and gizmos have had
    // first refusal. Never convert a click on a command into a weapon trigger.
    [HarmonyPatch(typeof(Selector),"HandleMapClicks")]
    static class PilotMapInput {
        [HarmonyPriority(Priority.First)]
        static bool Prefix()=>!Scene.Piloting||Scene.PilotMouse(Event.current);
    }

    static partial class Scene {
        // Zoom can pan toward the cursor. Before map input or draws use
        // that offset, let VP follow the exact position of our pre-tick pose.
        // VP still handles camera locks, shake and subcameras.
        [HarmonyPatch(typeof(CameraDriver),"Update")]
        static class PilotCamera {
            static void Postfix(){
                if(!LongEventHandler.ShouldWaitForEvent&&Piloting)WalkerPhysics.Follow(vehicle,input.Center);
            }
        }
        static bool pilotMode,validCursor,overMap;
        static readonly bool[] held=new bool[2];
        static IntVec3 cursor=IntVec3.Invalid;
        static readonly int[] pending={-1,-1};
        static readonly IntVec3[] clicked={IntVec3.Invalid,IntVec3.Invalid};
        static int nextAim;
        static Vector3 pointerWorld;
        static float freeYaw;
        static bool freeLook;
        // The grid can lag a walking pawn's drawn position by a cell. Only
        // assist a pawn directly under the cursor. Open ground stays free aim.
        const float HoverRadius=.46f;
        // The standing sprite extends beyond the torso at both ends. Use
        // a narrow circle at each end, including across cell boundaries.
        // Widening the whole torso would steal aim from adjacent ground.
        static float HoverScore(Pawn pawn){
            var delta=(pointerWorld-pawn.DrawPos).Yto0();
            float d=delta.sqrMagnitude;
            if(d>1.44f||!pawn.RaceProps.Humanlike||pawn.story?.bodyType==null||
               pawn.GetPosture()!=PawnPosture.Standing)return d;
            float scale=Mathf.Clamp(Mathf.Sqrt(pawn.ageTracker.CurLifeStage.bodySizeFactor),.65f,1.2f);
            bool lower=delta.z<0;
            var offset=lower?new Vector3(0,0,-.31f*scale):pawn.Drawer.renderer.BaseHeadOffsetAt(pawn.Rotation);
            float radius=(lower?.245f:.32f)*scale;
            return Mathf.Min(d,(delta-offset).sqrMagnitude*(HoverRadius*HoverRadius)/(radius*radius));
        }
        static Pawn HoveredPawn(IntVec3 cell){
            if(cell.Fogged(Map))return null;
            float best=HoverRadius*HoverRadius;
            Pawn closest=null;
            foreach(var offset in GenAdj.AdjacentCellsAndInside){
                var square=cell+offset;
                if(!square.InBounds(Map))continue;
                var list=square.GetThingList(Map);
                for(int i=0;i<list.Count;i++){
                    if(list[i] is not Pawn pawn||pawn==vehicle||pawn.Dead)continue;
                    float d=HoverScore(pawn);
                    if(d>best||pawn.Position.Fogged(Map)||InvisibilityUtility.IsHiddenFromPlayer(pawn))continue;
                    best=d;closest=pawn;
                }
            }
            return closest;
        }
        static bool OnCursor(LocalTargetInfo info)=>info.IsValid&&(info.Thing is Pawn pawn
            ?HoverScore(pawn)<=HoverRadius*HoverRadius
            :info.Cell==cursor||info.Thing is Building b&&GenAdj.OccupiedRect(b).Contains(cursor));
        internal static bool Piloting=>pilotMode&&Playing;
        static bool InControl=>Current.Game.PlayerHasControl&&Launcher.Seated&&vehicle.CanMoveFinal&&
            Find.Selector.SingleSelectedThing==vehicle&&(!Find.Targeter.IsTargeting||choosingBeacon);
        static bool Available=>InControl&&!SupportBusy;
        static bool HasFocus=>Application.isFocused;
        static bool MovementInput=>HasFocus&&!Find.TickManager.Paused&&WalkerPhysics.KeysFree()&&
            !Find.WindowStack.AnyWindowAbsorbingAllInput;
        static bool LiveInput=>MovementInput&&!Find.Targeter.IsTargeting&&!SupportBusy;
        static void CancelPulls(){
            for(int i=0;i<2;i++){ReleaseGun(i,true);held[i]=false;}
            pending[0]=pending[1]=-1;
            permits[0]=permits[1]=0;
        }
        static void SuspendWeapons(){
#if SD_CE
            ReleasePoint();
#endif
            validCursor=overMap=freeLook=false;cursor=IntVec3.Invalid;nextAim=0;
            CancelPulls();
        }
        static void ResetInput(){
            WalkerPhysics.Wish=Vector2.zero;WalkerPhysics.Shift=false;
            SuspendWeapons();
        }
        internal static void LeavePilot(){
            if(!pilotMode)return;
            if(SupportBusy)CancelBeacon();
            pilotMode=false;ResetInput();
            if(vehicle?.Spawned==true&&input!=null){
                CancelVolley(unit);
                ClearAim();
            }
            if(vehicle!=null&&WalkerPhysics.Controls(vehicle))WalkerPhysics.Stop();
        }
        static void TogglePilot(){
            if(pilotMode){LeavePilot();return;}
            if(!Playing||!Available||!WalkerPhysics.Begin(vehicle,false)){
                Reject("Select the drafted exosuit with its pilot aboard and finish any targeting order first.");return;
            }
            RelinquishAuto(unit);
            ResetInput();pilotMode=true;
        }
        static Command_Action PilotCommand(){
            string guns=Rearm.Summary(vehicle);
            string KeyHelp(int i){
                if(!input.Working(i))return "";
                string side=i==0?"Right":"Left";
                return side+" button "+(input.Kind(i) switch{
                    ArmWeapon.Gun=>"fires the Gatling. "+GunHelp,
                    ArmWeapon.Autocannon=>"fires the twin autocannon. Hold for alternating shots.",
                    ArmWeapon.AntiTank=>"fires one 120 mm anti-tank shell per press.",
                    ArmWeapon.Lumberer=>"fires one 75 mm shell per press.",
                    ArmWeapon.Torch=>"sprays flame up to 10 cells. Hold to sustain.",
                    ArmWeapon.Flak=>"fires a fan of flak. The cylinder reloads from reserve when empty.",
                    ArmWeapon.Shield=>input.Kind(1-i)==ArmWeapon.Shield?
                        "bashes forward. Both shields share bash recovery. Only one intercepts each hit.":
                        "bashes forward. The shield automatically guards the front while occupied.",
                    ArmWeapon.GatlingLaser=>"fires the Gatling laser. Hold to accelerate. At 75 pulses the gun cools for four seconds.",
                    _=>"fires one missile."
                })+" ";
            }
            string movement=input.Limping
                ?$"Limping at {GaitSpeed.LimpRate:P0} speed. Walls and closed doors block the suit. Columns, furniture, barricades, sandbags and fences still break on contact."
                :"Walls, columns, fences, cover and furniture break on contact.";
            var cmd=new FuelCommand{hull=vehicle,
                Order=-81,icon=SuitIcon(vehicle),defaultLabel=Piloting?"Exit pilot":"Pilot mode",
                defaultDesc=(Piloting?"Stop piloting and return to regular orders. Esc also exits.":
                    "WASD to move. Shift for full speed. Aim with the mouse. "+
                    KeyHelp(1)+KeyHelp(0)+
                    "Use the pilot’s stratagem commands to launch beacons.")+"\n"+guns+"\n"+movement
            };
            cmd.action=TogglePilot;
            if(!Piloting&&!Available)cmd.Disable("Select only the piloted exosuit and finish targeting first.");
            return cmd;
        }
        internal static void PilotKey(Event e){
            if(e==null||!WalkerPhysics.KeysFree()||(e.type!=EventType.KeyDown&&e.type!=EventType.KeyUp))return;
            switch(e.keyCode){
                case KeyCode.Space:
                    if(e.type==EventType.KeyDown){Find.TickManager.TogglePaused();ResetInput();}
                    e.Use();break;
                case KeyCode.Escape:
                    if(e.type==EventType.KeyDown){
                        if(choosingBeacon)CancelPicker();
                        else if(Launcher.Armed)CancelBeacon();
                        else LeavePilot();
                    }
                    e.Use();break;
                case KeyCode.W:case KeyCode.A:case KeyCode.S:case KeyCode.D:e.Use();break;
            }
        }
        static bool PointerOnMap(Vector2 p){
            if(p.x<0||p.y<0||p.x>=UI.screenWidth||p.y>=UI.screenHeight-35)return false;
            if(Find.WindowStack.GetWindowAt(p)!=null)return false;
            return true;
        }
        static IntVec3 MouseTile{
            get{
                pointerWorld=UI.MouseMapPosition();
                return pointerWorld.ToIntVec3();
            }
        }
        static Vector2 PointerPos=>UI.MousePositionOnUIInverted;
        static bool Key(KeyCode c)=>Input.GetKey(c);
        internal static bool PilotMouse(Event e){
            if(choosingBeacon&&Find.Targeter.IsTargeting)return true;
            if(e==null||e.button<0||e.button>1)return true;
            var type=e.type;
            if(type!=EventType.MouseDown&&type!=EventType.MouseUp&&type!=EventType.MouseDrag)return true;
            if(type==EventType.MouseUp){
                int i=1-e.button;
                if(held[i]){held[i]=false;if(input?.Kind(i)==ArmWeapon.Gun)ReleaseGun(i,false);}
            }
            if(type==EventType.MouseDown&&LiveInput&&PointerOnMap(PointerPos)){
                int arm=e.button==0?1:0;
                var cell=MouseTile;
                if(cell.InBounds(Map)){
                    overMap=true;
                    SetCursor(cell);
                    // A blocked click cannot launch a delayed rocket when a wall disappears.
                    if(input.Kind(arm)==ArmWeapon.Shield)Pull(arm);
                    else if(validCursor&&input.Working(arm)&&input.Socket(arm).HasAmmo){
                        clicked[arm]=cell;
                        pending[arm]=Now+145;
                        if(input.Kind(arm) is ArmWeapon.Gun or ArmWeapon.Autocannon or ArmWeapon.GatlingLaser or ArmWeapon.Torch)held[arm]=true;
                    }
                }
            }
            e.Use();return false;
        }
        static void PilotFrame(){
            if(!pilotMode)return;
            if(!Playing||!HasFocus||WorldRendererUtility.WorldSelected||!InControl||
                !WalkerPhysics.Controls(vehicle)||!WalkerPhysics.CanDrive(vehicle)){
                LeavePilot();return;
            }
            // Manual control includes stationary aiming. VF treats an
            // unmoving chassis as idle and otherwise disembarks the pilot.
            vehicle.ResetIdleTicks();
            if(!MovementInput){ResetInput();return;}
            WalkerPhysics.Shift=Key(KeyCode.LeftShift)||Key(KeyCode.RightShift);
            WalkerPhysics.Wish=new Vector2((Key(KeyCode.D)?1:0)-(Key(KeyCode.A)?1:0),
                                           (Key(KeyCode.W)?1:0)-(Key(KeyCode.S)?1:0)).normalized;
            if(SupportBusy){SuspendWeapons();return;}
            for(int i=0;i<2;i++)if(held[i]&&!Input.GetMouseButton(1-i)){
                held[i]=false;if(input.Kind(i)==ArmWeapon.Gun)ReleaseGun(i,false);
            }
            var cell=MouseTile;
            overMap=PointerOnMap(PointerPos)&&cell.InBounds(Map);
            if(overMap)SetCursor(cell);
            else {validCursor=false;CancelPulls();}
        }
        static void SetCursor(IntVec3 cell){
            if(cursor!=cell){
                nextAim=0;validCursor=false;cursor=cell;
                for(int i=0;i<2;i++)if(clicked[i]!=cursor)pending[i]=-1;
            }
            // Only a held CE rotary can steer an active queue. A volley or
            // rocket finishes on the accepted target. Launched rounds never turn.
            if(Busy&&!SteeringDuringSpin||permits[0]!=0||permits[1]!=0)return;
            var hovered=HoveredPawn(cell);
            if(Now<nextAim&&validCursor&&input.Targeted&&OnCursor(input.Lead.targetInfo)&&
               hovered==input.Lead.targetInfo.Thing as Pawn){
#if SD_CE
                var p=PilotFocus(input.Lead.targetInfo);
                if((!input.GunOK||SafePoint(input.Gun,p))&&(!input.PodOK||SafePoint(input.Pod,p))){
                    SetPoint(input.Lead.targetInfo);
                    return;
                }
#else
                return;
#endif
            }
#if !SD_CE
            if(Now<nextAim&&!validCursor)return;
#endif
            nextAim=Now+4;
            var list=cell.GetThingList(Map);
            Thing mark=(Thing)hovered??list.FirstOrDefault(x=>x is Building);
            LocalTargetInfo target=mark!=null?new LocalTargetInfo(mark):new LocalTargetInfo(cell);
            validCursor=Aim(target,true);
            if(!validCursor){
#if SD_CE
                ReleasePoint();
#endif
                CancelPulls();
                if(input.Gun.targetInfo.IsValid)input.Gun.SetTarget(LocalTargetInfo.Invalid);
                if(input.Pod.targetInfo.IsValid)input.Pod.SetTarget(LocalTargetInfo.Invalid);
                input.ReadTarget();
            }
        }
        // A cursor can indicate a bearing even when VF refuses a shot (range,
        // cover or the close-in safety radius). Follow it at the native slew
        // rate without creating a fake target or bypassing either trigger gate.
        static void FreeLookTick(){
            if(!Piloting||SupportBusy||input.Targeted||Busy){freeLook=false;return;}
            if(!freeLook){freeYaw=input.Lead.TurretRotation;freeLook=true;}
            var d=(pointerWorld-input.Center).Yto0();
            if(overMap&&d.sqrMagnitude>.035f){
                float want=Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg;
                freeYaw=Mathf.MoveTowardsAngle(freeYaw,want,input.Lead.def.rotationSpeed);
            }
            foreach(var arm in vehicle.CompVehicleTurrets.Turrets){
                arm.UpdateRotationLock();
                arm.TurretRotationTargeted=arm.TurretRotation=freeYaw;
            }
        }
        static void PilotTick(){
            if(!Piloting||!overMap||!validCursor||!LiveInput||!input.Targeted||!OnCursor(input.Lead.targetInfo))return;
            for(int i=0;i<2;i++){
                bool click=pending[i]>=Now&&cursor==clicked[i];
                if((click||held[i])&&Pull(i))pending[i]=-1;
            }
        }
    }
}
