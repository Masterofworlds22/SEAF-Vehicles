using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Vehicles;
#if SD_CE
using CombatExtended;
#endif

namespace RetrofitProof {
    // Headless probe only. Give the attackers orders, never manufacture damage or modify a shot.
    // PATRIOT_CASE=battle-blaster[-steelbolted], BATTLE_COUNT=1..5, BATTLE_TICKS=10800.
    internal static partial class Program {
        static readonly string[] battleKits={"stock","steel","bolted","welded","steelbolted","steelwelded"};
        static readonly string[] battleParts={"Hull","Hips","ArmLeft","ArmRight","LegLeft","LegRight"};
        static Battle fight;

        static void BattleHooks(Harmony h){
            HarmonyMethod Hook(string name)=>new HarmonyMethod(typeof(Program),name){priority=Priority.Last};
            h.Patch(AccessTools.Method(typeof(VehiclePawn),"Notify_DamageImpact"),prefix:Hook(nameof(BattleImpact)));
            h.Patch(AccessTools.Method(typeof(VehiclePawn),"Kill",new[]{typeof(DamageInfo?),typeof(DestroyMode),typeof(bool)}),
                prefix:Hook(nameof(BattleKill)));
            h.Patch(AccessTools.Method(typeof(VehicleComponent),"TakeDamage",
                new[]{typeof(VehiclePawn),typeof(DamageInfo).MakeByRefType(),typeof(bool)}),
                prefix:Hook(nameof(BeforeVF)),postfix:Hook(nameof(AfterVF)));
#if SD_CE
            int sources=0;
            foreach(string owner in new[]{"CombatExtended.Compatibility.VehiclesCompat.VehicleArmorPatch",
                    "CH4AcKO3.VehicleTurretStabilizer.CeVehicleArmorBridge"}){
                var type=AccessTools.TypeByName(owner);
                if(type==null)continue;
                var method=AccessTools.Method(type,"DamageComponent",new[]{typeof(VehicleComponent),typeof(float),
                    typeof(DamageInfo),typeof(VehicleComponent.Penetration)});
                if(method==null)continue;
                h.Patch(method,prefix:Hook(nameof(BeforeCE)),postfix:Hook(nameof(AfterCE)));
                LogLine("Battle CE observer "+owner);
                sources++;
            }
            Require(sources>0,"no CE vehicle damage observer");
            Type melee=typeof(Verb_MeleeAttackCE);
#else
            Type melee=typeof(Verb_MeleeAttack);
#endif
            h.Patch(AccessTools.Method(melee,"TryCastShot"),prefix:Hook(nameof(BattleSwing)));
        }
        static void BattleSwing(Verb __instance){
            if(fight!=null&&__instance.CurrentTarget.Thing==v)
                foreach(var a in fight.team)if(a.pawn==__instance.Caster)a.swings++;
        }
        static void BattleKill(VehiclePawn __instance){
            if(fight!=null&&__instance==v)fight.killed=true;
        }
        static void BattleImpact(VehiclePawn __instance,VehicleComponent.DamageResult __0){
            if(fight==null||__instance!=v)return;
            fight.impacts++;
            if(fight.firstImpact<0)fight.firstImpact=fight.elapsed;
            fight.Event("impact",__0.damageInfo,__0.penetration,null,0);
        }
        // VF mutates dinfo during its roll. Save the original values at entry.
        readonly struct BeforeHit {
            public readonly float hp;
            public readonly DamageInfo damage;
            public readonly bool watch;
            public BeforeHit(VehicleComponent part,DamageInfo d){
                watch=fight!=null&&part.vehicle==v;
                hp=watch?part.Health:0;
                damage=d;
            }
        }
        static void BeforeVF(VehicleComponent __instance,DamageInfo __1,out BeforeHit __state)=>__state=new(__instance,__1);
        static void AfterVF(VehicleComponent __instance,VehicleComponent.Penetration __result,BeforeHit __state){
            if(__state.watch)fight.Event("VF",__state.damage,__result,__instance,__state.hp);
        }
#if SD_CE
        static void BeforeCE(VehicleComponent __0,DamageInfo __2,out BeforeHit __state)=>__state=new(__0,__2);
        static void AfterCE(VehicleComponent __0,VehicleComponent.Penetration __3,BeforeHit __state){
            if(__state.watch)fight.Event("CE",__state.damage,__3,__0,__state.hp);
        }
#endif
        static int BattleNumber(string key,int fallback,int low,int high){
            var raw=Environment.GetEnvironmentVariable("BATTLE_"+key);
            int n=string.IsNullOrEmpty(raw)?fallback:int.Parse(raw,CultureInfo.InvariantCulture);
            Require(n>=low&&n<=high,"invalid BATTLE_"+key);
            return n;
        }
        static string Num(float x)=>x.ToString("0.####",CultureInfo.InvariantCulture);

        sealed class Combatant {
            public Pawn pawn;
            public ThingWithComps weapon;
            public int startShots,shots,swings,first=-1,last=-1,reloads=0,reorders,dry=-1,offOrder=-1;
            public string ammo="",quality="",accuracy="",job="";
            public IntVec3 from;
            public int magazine=0,initialAmmo=0,skill=-1;
#if SD_CE
            public CompAmmoUser feed;
            public int previous;
            public void IssueAmmo(string name,int loads){
                feed=weapon.TryGetComp<CompAmmoUser>();
                Require(feed!=null&&feed.UseAmmo&&feed.HasMagazine,"expected CE ammunition on "+weapon.def.defName);
                var def=(AmmoDef)Def(name);
                Require(feed.CurAmmoSet.ammoTypes.Any(x=>x.ammo==def),"incompatible "+name+" on "+weapon.def.defName);
                // A single initial load, then only ordinary CE reload jobs from a finite inventory.
                feed.ResetAmmoCount(def);
                previous=magazine=feed.CurMagCount;
                initialAmmo=magazine*loads;
                ammo=name;
                for(int n=initialAmmo-magazine;n>0;){
                    var stack=ThingMaker.MakeThing(def);
                    stack.stackCount=Math.Min(n,def.stackLimit);
                    n-=stack.stackCount;
                    Require(pawn.inventory.innerContainer.TryAdd(stack,false),"issuing "+name);
                }
                pawn.TryGetComp<CompInventory>()?.UpdateInventory();
                Require(feed.CanBeFiredNow&&feed.CurrentAmmo==def&&
                    pawn.inventory.innerContainer.Where(x=>x.def==def).Sum(x=>x.stackCount)==initialAmmo-magazine,
                    "CE starting load");
            }
#endif
            public void Order(bool melee){
                var j=JobMaker.MakeJob(melee?JobDefOf.AttackMelee:JobDefOf.AttackStatic,v);
                j.maxNumStaticAttacks=int.MaxValue;
                j.maxNumMeleeAttacks=int.MaxValue;
                j.endIfCantShootTargetFromCurPos=!melee;
                j.playerForced=true;
                pawn.jobs.StartJob(j,JobCondition.InterruptForced);
                Require(pawn.CurJobDef==j.def&&pawn.CurJob?.targetA.Thing==v,"attack job "+pawn.ThingID);
            }
            public string Observe(Battle b){
                int old=shots;
                shots=b.melee?swings:pawn.records.GetAsInt(RecordDefOf.ShotsFired)-startShots;
                if(shots>old){
                    if(first<0)first=b.elapsed;
                    last=b.elapsed;
                    b.lastAttack=last;
                    if(b.firstAttack<0)b.firstAttack=first;
                }
                if(!pawn.Spawned||pawn.Dead||pawn.Downed)return "attacker_lost";
                job=pawn.CurJobDef?.defName??"none";
                if(!b.melee&&swings!=0)return "unexpected_melee";
#if SD_CE
                if(feed!=null){
                    int current=feed.CurMagCount;
                    if(previous<current)reloads++;
                    previous=current;
                    if(!feed.HasAmmoOrMagazine&&dry<0)dry=b.elapsed;
                    if(dry>=0)return null;
                }
#endif
                if(!b.melee&&pawn.equipment.Primary!=weapon)return "weapon_changed";
                if(!b.melee&&pawn.Position!=from)return "shooter_moved";
                if(v.Destroyed||!v.Spawned)return null;
                // CE interrupts AttackStatic to reload and normally resumes it. Never restart
                // warmups, cooldowns or a reload. Record any explicit recovery order.
                if((pawn.CurJobDef==(b.melee?JobDefOf.AttackMelee:JobDefOf.AttackStatic)&&pawn.CurJob.targetA.Thing==v)
                    ||job.IndexOf("reload",StringComparison.OrdinalIgnoreCase)>=0||pawn.stances.FullBodyBusy)
                    offOrder=-1;
                else if(offOrder<0)offOrder=b.elapsed;
                else if(b.elapsed-offOrder>=30){
                    if(reorders>=4)return "order_interrupted";
                    reorders++;
                    Order(b.melee);
                    offOrder=-1;
                }
                if(b.elapsed-Math.Max(last,0)>1800)return last<0?"no_attack":"attack_stalled";
                return null;
            }
        }

        sealed class Battle {
            public string kit,enemy,kind,gun,ammo;
            public int count,loads,random,start,limit,spacing;
            public bool human,melee,killed;
            public readonly List<Combatant> team=new();
            public readonly VehicleComponent[] parts=new VehicleComponent[6];
            public readonly float[] lastHp=new float[6];
            // VF rounds HealthPercent to whole percentage points. A limb can
            // stop working with a fraction of a hit point still recorded.
            public readonly int[] failedAt={-1,-1,-1,-1,-1,-1};
            public int elapsed=>Tick-start;
            public int impacts,firstImpact=-1,firstAttack=-1,lastAttack=-1,firstLoss=-1,firstBroken=-1;
            public int penCalls,stoppedCalls,firstPen=-1,ceCalls,vfCalls,firstUndrafted=-1;
            public float penLoss,stoppedLoss,firstPenBefore,firstPenMax,wearBeforePen,incomingPen;
            public string firstPart="",firstBreak="",reason="";
            public float hpStart,hpNow,injuriesStart,maxMove,heading,bodySharp,limbSharp,blunt;
            public int initialGun,initialPod,foreign;
            public StreamWriter events,hp,actors;
            public string id=>backend+","+enemy+","+count+","+random+","+kit;
            public int Attacks=>team.Sum(a=>a.shots);
            public float Injuries=>operatorPawn.health.hediffSet.hediffs.OfType<Hediff_Injury>().Sum(x=>x.Severity);
            public void Event(string source,DamageInfo damage,VehicleComponent.Penetration pen,VehicleComponent component,float before){
                string name=component?.props.key??"";
                string who=damage.Instigator?.ThingID??"";
                if(component!=null){
                    float loss=before-component.Health;
                    if(source=="VF")vfCalls++;else ceCalls++;
                    if(pen==VehicleComponent.Penetration.Penetrated){
                        penCalls++;
                        penLoss+=loss;
                        // CE may make an armor call and a bulk call for one hit. Do not count
                        // either as a second impact or a fresh breach on an already dead part.
                        if(firstPen<0&&before>0){
                            firstPen=elapsed;
                            firstPart=name;
                            firstPenBefore=before;
                            firstPenMax=component.MaxHealth;
                            incomingPen=damage.ArmorPenetrationInt;
                            wearBeforePen=stoppedLoss;
                        }
                    }else{
                        stoppedCalls++;
                        stoppedLoss+=loss;
                    }
                }else if(damage.Instigator is Pawn shooter&&!team.Any(a=>a.pawn==shooter))foreign++;
                events.WriteLine($"{id},{elapsed},{source},{who},{name},{pen},{damage.Def?.defName},{damage.Weapon?.defName},"+
                    $"{Num(damage.Amount)},{Num(damage.ArmorPenetrationInt)},{(component==null?"":Num(before))},"+
                    $"{(component==null?"":Num(component.Health))},{(component==null?"":Num(component.MaxHealth))}");
            }
            public void Configure(){
                human=enemy is "rifle" or "rifleap" or "lmg" or "lmgap" or "lmgsabot";
                melee=enemy=="scyther";
                (kind,gun,ammo)=enemy switch {
                    "rifle"=>("Mercenary_Gunner","Gun_AssaultRifle","Ammo_556x45mmNATO_FMJ"),
                    "rifleap"=>("Mercenary_Gunner","Gun_AssaultRifle","Ammo_556x45mmNATO_AP"),
                    "lmg"=>("Mercenary_Gunner","Gun_LMG","Ammo_303British_FMJ"),
                    "lmgap"=>("Mercenary_Gunner","Gun_LMG","Ammo_303British_AP"),
                    "lmgsabot"=>("Mercenary_Gunner","Gun_LMG","Ammo_303British_Sabot"),
                    "lancer"=>("Mech_Lancer","Gun_ChargeLance","Ammo_5x35mmCharged"),
                    "pikeman"=>("Mech_Pikeman","Gun_Needle","Ammo_5x50mmCaseless_Sabot"),
                    "blaster"=>("Mech_CentipedeBlaster","Gun_ChargeBlasterHeavy","Ammo_12x64mmCharged"),
                    "scyther"=>("Mech_Scyther","",""),
                    _=>throw new ArgumentException("unknown enemy "+enemy)
                };
#if !SD_CE
                Require(!human||enemy is "rifle" or "lmg","specialty ammo needs CE");
#endif
                Require(!melee||count==1,"one melee attacker only");
                Require(spacing==1||count==3&&!melee,"extra separation requires a three-shooter line");
                loads=BattleNumber("MAGAZINES",human?9:7,1,16);
            }
            public void SpawnEnemy(int i){
                var faction=human?Faction.OfPirates:Faction.OfMechanoids;
                if(human&&(faction==null||!faction.HostileTo(Faction.OfPlayer)))
                    faction=Find.FactionManager.AllFactionsListForReading.FirstOrDefault(f=>
                        !f.def.hidden&&!f.defeated&&f.def.humanlikeFaction&&f.HostileTo(Faction.OfPlayer));
                Require(faction!=null&&faction.HostileTo(Faction.OfPlayer),"missing enemy faction for "+kind);
                var race=DefDatabase<PawnKindDef>.GetNamed(kind);
                var p=PawnGenerator.GeneratePawn(new PawnGenerationRequest(race,faction,forceGenerateNewPawn:true,
                    canGeneratePawnRelations:false,mustBeCapableOfViolence:true,allowPregnant:false,allowAddictions:false,
                    forcedXenotype:human?XenotypeDefOf.Baseliner:null,biocodeWeaponChance:0f));
                var a=new Combatant{pawn=p,from=At(melee?4:13,(2*i-count+1)*spacing)};
                team.Add(a);
                if(human){
                    p.equipment.DestroyAllEquipment(DestroyMode.Vanish);
                    var weapon=(ThingWithComps)ThingMaker.MakeThing(Def(gun));
                    p.equipment.AddEquipment(weapon);
                    var s=p.skills.GetSkill(SkillDefOf.Shooting);
                    s.Level=10;
                    a.skill=s.Level;
                }
                if(!melee){
                    a.weapon=p.equipment.Primary;
                    Require(a.weapon!=null&&a.weapon.def.defName==gun,"unexpected weapon "+a.weapon?.def.defName+" for "+kind);
                    a.weapon.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Normal,ArtGenerationContext.Outsider);
                    if(a.weapon.TryGetQuality(out var q))a.quality=q.ToString();
                    if(human)Require(a.quality=="Normal"&&a.skill==10,"raider baseline");
                    p.inventory.innerContainer.ClearAndDestroyContents(DestroyMode.Vanish);
#if SD_CE
                    a.IssueAmmo(ammo,loads);
#endif
                }
                Require(a.from.Standable(map)&&a.from.GetFirstPawn(map)==null,"blocked spawn "+a.from);
                GenSpawn.Spawn(p,a.from,map,Rot4.West);
                Require(p.HostileTo(v)&&!p.Dead&&!p.Downed,"unavailable enemy "+p.ThingID);
                if(!melee){
                    // The generated gunner may have a belt incompatible with
                    // the designated rifle. Record and remove blocking apparel.
                    if(human)foreach(var gear in p.apparel.WornApparel.ToArray()){
                        if(gear.AllowVerbCast(p.equipment.PrimaryEq.PrimaryVerb))continue;
                        LogLine("Blocking apparel "+p.ThingID+" "+gear.def.defName);
                        p.apparel.Remove(gear);gear.Destroy();
                    }
                    var verb=p.TryGetAttackVerb(v,true,false);
                    string why="";
                    bool clear=verb!=null&&!verb.IsMeleeAttack&&verb==p.equipment.PrimaryEq.PrimaryVerb&&verb.CanHitTarget(v);
#if SD_CE
                    if(!clear&&verb is Verb_LaunchProjectileCE ce)ce.CanHitTarget(v,out why);
#endif
                    Require(clear,"no shot "+p.ThingID+" "+a.from+" "+verb+" "+why);
                    a.accuracy=Num(p.GetStatValue(StatDefOf.ShootingAccuracyPawn));
                }
                a.startShots=p.records.GetAsInt(RecordDefOf.ShotsFired);
            }
            public void Arm(){
                object[] facing={v,0f};
                Require((bool)Call("ArmorHeading",facing),"missing cab pose");
                heading=(float)facing[1];
                bodySharp=Sharp(v);limbSharp=Sharp(v,2);blunt=Blunt(v);
                for(int i=0;i<6;i++){
                    var part=parts[i]=v.statHandler.GetComponent(battleParts[i]);
                    lastHp[i]=part.Health;
                    Require(Math.Abs(lastHp[i]-part.MaxHealth)<.001f,"damaged "+battleParts[i]);
                    hpStart+=part.Health;
                }
                hpNow=hpStart;
                initialGun=Gun(v).shellCount;initialPod=Pod(v).shellCount;
                injuriesStart=Injuries;
                for(int i=0;i<count;i++){
                    Rand.PushState(unchecked(random+29+i*919));
                    try{SpawnEnemy(i);}finally{Rand.PopState();}
                }
                start=Tick;
                foreach(var a in team)a.Order(melee);
                Snapshot();
                State(v);
                LogLine($"Fight {id} {kind} x{count} {v.ThingID} at {site} pilot={operatorPawn.ThingID} "+
                    $"attackers={string.Join(" ",team.Select(a=>a.pawn.ThingID+"@"+a.from))} ammo={team[0].ammo} tick={start}");
            }
            public void Snapshot(){
                hp.WriteLine($"{id},{elapsed},{Attacks},{impacts},{Num(hpNow)},{string.Join(",",lastHp.Select(Num))},"+
                    $"{Num(map.skyManager.CurSkyGlow)},{map.weatherManager.curWeather.defName},{Num(Injuries)}");
            }
            public void Observe(){
                string stop=null;
                foreach(var a in team){
                    var issue=a.Observe(this);
                    if(issue!=null)stop=issue;
                }
                hpNow=0;
                for(int i=0;i<6;i++){
                    float now=parts[i].Health;
                    if(now>lastHp[i]+.001f)stop="repair_detected";
                    if(now<lastHp[i]&&firstLoss<0)firstLoss=elapsed;
                    if(parts[i].HealthPercent<=0&&failedAt[i]<0){
                        failedAt[i]=elapsed;
                        if(firstBroken<0){firstBroken=elapsed;firstBreak=battleParts[i];}
                    }
                    lastHp[i]=now;hpNow+=now;
                }
                if(v.Destroyed||v.Dead)reason="destroyed";
                else if(!v.Spawned)reason="despawned";
                else if(!v.AllPawnsAboard.Contains(operatorPawn)||operatorPawn.Dead||operatorPawn.Downed)reason="pilot_lost";
                else if(Gun(v).shellCount!=initialGun||Pod(v).shellCount!=initialPod)reason="returned_fire";
                else if(stop!=null)reason=stop;
                else if(foreign>0)reason="foreign_hit";
                else if(team.All(a=>a.dry>=0)&&elapsed-lastAttack>60)reason="ammo_exhausted";
                else if(elapsed>=limit)reason="time_limit";
                if(v.Spawned){
                    if(!v.Drafted&&firstUndrafted<0)firstUndrafted=elapsed;
                    maxMove=Math.Max(maxMove,v.Position.DistanceTo(site));
                }
                if(elapsed%(elapsed<=1800?60:300)==0||reason!="")Snapshot();
            }
            public void Report(StreamWriter rows){
                foreach(var a in team){
                    var pos=a.from-site;
                    actors.WriteLine($"{id},{a.pawn.ThingID},{a.pawn.Faction?.def.defName},{kind},{pos.x},{pos.z},"+
                        $"{gun},{a.quality},{a.skill},{a.accuracy},{a.ammo},{a.magazine},{a.initialAmmo},{a.reloads},{a.dry},"+
                        $"{a.shots},{a.first},{a.last},{a.reorders},{a.job}");
                }
                bool aboard=v.Spawned&&v.AllPawnsAboard.Contains(operatorPawn);
                rows.WriteLine($"{id},{start},{limit},{elapsed},{Num(elapsed/60f)},{reason},{killed},{v.Destroyed},{melee},"+
                    $"{Attacks},{firstAttack},{lastAttack},{impacts},{firstImpact},{firstLoss},{firstBroken},{firstBreak},"+
                    $"{Num(hpStart)},{Num(hpNow)},{string.Join(",",lastHp.Select(Num))},{vfCalls},{ceCalls},{penCalls},"+
                    $"{stoppedCalls},{Num(penLoss)},{Num(stoppedLoss)},{firstPen},{firstPart},{Num(firstPenBefore)},"+
                    $"{Num(firstPenMax)},{Num(incomingPen)},{Num(wearBeforePen)},{firstUndrafted},{Num(maxMove)},"+
                    $"{foreign},{operatorPawn.Dead},{operatorPawn.Downed},{operatorPawn.Spawned},{aboard},"+
                    $"{Num(injuriesStart)},{Num(Injuries)},{team.Sum(a=>a.reloads)},{team.Sum(a=>a.reorders)},"+
                    $"{Num(heading)},{Num(bodySharp)},{Num(limbSharp)},{Num(blunt)},{string.Join(",",failedAt)},{spacing}");
                events.Flush();hp.Flush();actors.Flush();rows.Flush();
                LogLine($"End {id} {reason} at {elapsed} ticks, attacks={Attacks} impacts={impacts} "+
                    $"HP={Num(hpNow)}/{Num(hpStart)} firstPen={firstPen} firstLoss={firstLoss} pilotDead={operatorPawn.Dead}");
            }
        }

        static void BattleWeather(){
            if(map.weatherManager.curWeather!=WeatherDefOf.Clear)map.weatherManager.TransitionTo(WeatherDefOf.Clear);
            map.weatherManager.lastWeather=WeatherDefOf.Clear;
            map.skyManager.ForceSetCurSkyGlow(1f);
        }
        static CellRect battleField;
        static void BattleLane(){
            foreach(var p in map.mapPawns.FreeColonistsSpawned.ToArray()){
                if(p.drafter==null||p.Downed)continue;
                p.drafter.Drafted=true;
                p.drafter.FireAtWill=false;
            }
            bool Available(IntVec3 cell){
                if(!cell.InBounds(map)||map.roofGrid.RoofAt(cell)?.isThickRoof==true)return false;
                foreach(var t in cell.GetThingList(map)){
                    if(t is Pawn or Blueprint or Frame)return false;
                    if(t is Building&&!t.def.building.isNaturalRock)return false;
                }
                return true;
            }
            var prefer=map.Center+new IntVec3(0,0,-30);
            var center=GenRadial.RadialCellsAround(map.Center,48,true).OrderBy(c=>c.DistanceToSquared(prefer))
                .FirstOrDefault(mid=>CellRect.CenteredOn(mid,21,11).All(Available));
            battleField=CellRect.CenteredOn(center,21,11);
            Require(battleField.All(Available),"no unobstructed 21x11 site on "+map.Size);
            site=center-new IntVec3(6,0,0);
            foreach(var c in battleField)if(c.Roofed(map))map.roofGrid.SetRoof(c,null);
            foreach(var c in battleField){
                foreach(var t in c.GetThingList(map).ToArray())
                    if(t.Spawned&&(t is Building or Plant or Fire or Filth||t.def.category==ThingCategory.Item))
                        t.Destroy(DestroyMode.Vanish);
                if(c.Fogged(map))map.fogGrid.Unfog(c);
                if(!c.Standable(map))map.terrainGrid.SetTerrain(c,TerrainDefOf.Soil);
                map.terrainGrid.SetTerrain(c,TerrainDefOf.PavedTile);
            }
            LogLine("Cleared battle lane "+battleField+" center="+center);
            Focus(center,10.8f);
        }
        static void BattleUpgrade(string spec){
            bool steel=spec.StartsWith("steel");
            int tier=spec.EndsWith("bolted")?1:spec.EndsWith("welded")?2:0;
            if(steel)Unlock(v,0);
            if(tier>0)Unlock(v,10+tier);
            CheckPlates(v,tier,steel);
        }
        static IEnumerable<int> BattleReady(Battle b){
            Require(Fleet().Count==0,"use a fresh seed without parked vehicles");
            BattleWeather();
            Rand.PushState(b.random);
            try{
                v=(VehiclePawn)Call("NewPatriot",site,map,Rot4.East,false);
                operatorPawn=PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist,Faction.OfPlayer,
                    forceGenerateNewPawn:true,canGeneratePawnRelations:false,mustBeCapableOfViolence:true,
                    allowPregnant:false,allowAddictions:false,forcedXenotype:XenotypeDefOf.Baseliner));
                GenSpawn.Spawn(operatorPawn,At(-3,-2),map);
                operatorPawn.drafter.Drafted=true;
            }finally{Rand.PopState();}
            foreach(var f in Step(32))yield return 0;
            BattleUpgrade(b.kit);
            foreach(var f in Step(16))yield return 0;
            Require((bool)Call("Fit",operatorPawn)&&v.TryAddPawn(operatorPawn,v.GetHandler("pilot")),"battle pilot");
            v.ignition.Drafted=true;
            Find.Selector.ClearSelection();Find.Selector.Select(v,false,false);
            foreach(var f in Step(135))yield return 0;
            Require(v.Drafted&&v.AllPawnsAboard.Contains(operatorPawn)&&!Piloting,"idle pilot aboard");
            foreach(string label in new[]{"Auto minigun","Auto rockets"}){
                var option=Option(label);
                if(option.isActive())option.toggleAction();
                Require(!option.isActive(),"fire enabled "+label);
            }
            BattleWeather();
            b.Arm();
        }
        static IEnumerable<int> BattleCleanup(Battle b){
            Find.Selector.ClearSelection();
            foreach(var a in b.team){
                if(a.pawn.Spawned)a.pawn.Destroy();
                if(a.pawn.Corpse?.Spawned==true)a.pawn.Corpse.Destroy();
            }
            if(v.Spawned){
                v.ignition.Drafted=false;
                if(v.AllPawnsAboard.Contains(operatorPawn))v.DisembarkPawn(operatorPawn);
                v.Destroy(DestroyMode.Vanish);
            }
            if(operatorPawn.Spawned)operatorPawn.Destroy();
            if(operatorPawn.Corpse?.Spawned==true)operatorPawn.Corpse.Destroy();
            // Drain any final projectiles before preparing another freshly spawned suit.
            foreach(var f in Step(120))yield return 0;
            foreach(var c in battleField){
                foreach(var t in c.GetThingList(map).ToArray()){
                    if(t.Spawned&&t is not Pawn&&(t is Building||t is Fire||t is Filth||t is Plant||t.def.category==ThingCategory.Item))
                        t.Destroy(DestroyMode.Vanish);
                }
            }
            foreach(var f in Step(16))yield return 0;
        }
        static IEnumerable<int> ArmorBattles(){
            string[] tokens=mode.Split('-');
            Require(tokens.Length is 2 or 3&&tokens[0]=="battle","battle-ENEMY[-KIT]");
            var setups=tokens.Length==3?new[]{tokens[2]}:battleKits;
            Require(setups.All(t=>battleKits.Contains(t)),"unknown armor configuration");
            int limit=BattleNumber("TICKS",10800,60,36000),count=BattleNumber("COUNT",1,1,5);
            int random=BattleNumber("SEED",1701,1,int.MaxValue),batch=BattleNumber("BATCH",96,1,256);
            int spacing=BattleNumber("SPACING",1,1,2);
            // Rotate the first suit across seeds to balance time and pawn-ID effects.
            int shift=(random%setups.Length+setups.Length-1701%setups.Length)%setups.Length;
            setups=setups.Skip(shift).Concat(setups.Take(shift)).ToArray();
            bool capture=BattleNumber("CAPTURE",0,0,1)==1;
            manual=true;
            Require(!DebugSettings.godMode,"god mode must be off");
            DebugSettings.enableStoryteller=false;
            BattleLane();
            if(limit<7200)LogLine("Short diagnostic run only");
            const string heading="backend,enemy,count,seed,kit,";
            const string health="hull,hips,armLeft,armRight,legLeft,legRight,";
            StreamWriter NewFile(string suffix,string header){
                var stream=new StreamWriter(Path.Combine(root,"battle"+suffix+".csv"),false);
                stream.WriteLine(heading+header);
                return stream;
            }
            using var rows=NewFile("","startTick,limitTicks,ticks,seconds,reason,killCalled,destroyed,melee,"+
                "attacks,firstAttack,lastAttack,impacts,firstImpact,firstLoss,firstBroken,brokenPart,startHP,endHP,"+health+
                "vfCalls,ceCalls,penetratedCalls,otherCalls,penetratedHP,otherHP,firstPen,firstPenPart,firstPenBefore,"+
                "firstPenMax,firstPenAP,otherHPBeforePen,firstUndrafted,maxMove,foreignHits,pilotDead,pilotDown,pilotSpawned,"+
                "pilotAboard,injuryStart,injuryEnd,reloads,reorders,heading,bodySharp,limbSharp,blunt,"+
                "hullOut,hipsOut,armLeftOut,armRightOut,legLeftOut,legRightOut,spacing");
            using var events=NewFile("-events","tick,source,instigator,part,penetration,damageDef,weapon,amount,ap,before,after,max");
            using var hp=NewFile("-hp","tick,attacks,impacts,hp,"+health+"sky,weather,injury");
            using var actors=NewFile("-attackers","pawn,faction,kind,dx,dz,weapon,quality,shooting,accuracy,ammo,"+
                "magazine,totalRounds,reloads,dryTick,attacks,firstAttack,lastAttack,reorders,finalJob");
            foreach(string kit in setups){
                var b=new Battle{kit=kit,enemy=tokens[1],count=count,random=random,limit=limit,spacing=spacing,events=events,hp=hp,actors=actors};
                b.Configure();
                foreach(var f in BattleReady(b))yield return 0;
                fight=b;
                try{
                    while(b.reason==""){
                        for(int i=0;i<batch&&b.reason=="";i++){
                            BattleWeather();
                            // Pair random streams by elapsed tick, independent of rendering or previous kills.
                            // The world and pawn IDs still advance. This is a controlled exposure, not a replay.
                            int before=Tick;
                            Rand.PushState(unchecked(random*486187739+b.elapsed*16777619));
                            try{Find.TickManager.DoSingleTick();}finally{Rand.PopState();}
                            if(Tick!=before+1)throw new InvalidOperationException("unexpected tick progression");
                            b.Observe();
                        }
                        if(capture&&b.firstAttack>=0&&b.reason==""){
                            capture=false;
                            foreach(var f in Shot("battle-first"))yield return 0;
                        }
                        yield return 0;
                    }
                }finally{fight=null;}
                b.Report(rows);
                Require(b.Attacks>0&&b.team.All(a=>a.shots>0),"inactive attacker "+b.id);
                Require(b.reason is "destroyed" or "time_limit" or "ammo_exhausted" or "pilot_lost",
                    "invalid trial "+b.id+" "+b.reason);
                Require(b.foreign==0,"uncontrolled damage "+b.id);
                if(kit!=setups[^1])foreach(var f in BattleCleanup(b))yield return 0;
            }
        }
    }
}
