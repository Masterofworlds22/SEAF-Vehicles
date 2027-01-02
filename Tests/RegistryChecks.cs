using System;
using System.IO;
using System.Xml;
using HarmonyLib;
using Patriot;
using K=SuperDestroyer.StratagemKind;

namespace RetrofitProof {
    internal static partial class Program {
        // In the disposable process only, alias OUR last definition to an
        // occupied slot. No registry insertion, no yield and no ship edits.
        static void DuplicateVehicleSlot(){
            var guard=AccessTools.Method(typeof(PatriotMod).Assembly.GetType("Patriot.VehicleStratagems"),"Verify");
            var verify=(Action)guard.CreateDelegate(typeof(Action));
            var def=SuperDestroyer.StratagemDef.For(factoryKinds[3]);
            var saved=def.kind;
            verify();
            string message=null;
            try{
                def.kind=factoryKinds[2];
                verify();
            }catch(InvalidOperationException ex){message=ex.Message;}
            finally{def.kind=saved;}
            verify();
            Require(message!=null&&message.Contains("20002")&&message.Contains("SEAF_EXO51_Deployment")&&
                message.Contains("SEAF_EXO55_Deployment")&&message.Contains("No fallback ID"),"unreported slot conflict "+message);
            LogLine("Synthetic duplicate rejected, original definition restored. "+message);
        }

        // Constructed documents exercise fail-closed cases without damaging a colony.
        static void RegistryChecks(){
            if(mode=="factorydirect")DuplicateVehicleSlot();
            var method=AccessTools.Method(typeof(PatriotMod).Assembly.GetType("Patriot.VehicleSave"),"Upgrade");
            var migrate=(Func<XmlElement,int>)method.CreateDelegate(typeof(Func<XmlElement,int>));
            const string component="<li Class='SuperDestroyer.GameComponent_SD'>";
            const string header="<meta><modIds><li>mow.seafvehicles.patriot</li></modIds>"+
                "<modNames><li>SEAF Vehicles: Patriot (Retrofit experiment)</li></modNames></meta>";
            const string order="<li><contractId>3</contractId><kind>49</kind></li>";
            const string old="<li><id>3</id><loadout><li>49</li></loadout><preparedKind>49</preparedKind>"+
                "<sentryReadyTicks><keys><li>49</li></keys><values><li>0</li></values></sentryReadyTicks></li>";
            const string job="<curJob><def>SD_EnterCode</def><targetB>(49, 0, 0)</targetB><count>3</count></curJob>";
            const string native="<li><id>4</id><loadout><li>OrbitalGas</li><li>EagleNapalm</li><li>SentryMortarGas</li></loadout></li>";
            XmlElement Doc(string hire,string calls=order,string meta=header,string marker=""){
                var doc=new XmlDocument();
                doc.LoadXml("<savegame>"+meta+"<game><components>"+component+marker+"<contracts>"+hire+"</contracts>"+
                    "<calls>"+calls+"</calls></li></components><maps>"+job+job.Replace(">3<",">4<")+
                    job.Replace("SD_EnterCode","Goto")+"<seafFactoryId>49</seafFactoryId></maps></game></savegame>");
                return doc.DocumentElement;
            }
            void Reject(XmlElement doc){
                string original=doc.OuterXml;
                try{migrate(doc);}
                catch(InvalidDataException){Require(original==doc.OuterXml,"partial migration on error");return;}
                throw new Exception("unsafe legacy registry input was accepted");
            }
            Reject(Doc(old,meta:""));
            Reject(Doc(old,meta:header.Replace("Retrofit experiment","stable")));
            Reject(Doc(old,marker:"<seafVehicleRegistry>1</seafVehicleRegistry>"));
            Reject(Doc(old,marker:"<seafVehicleRegistry>2</seafVehicleRegistry>"));
            Reject(Doc(old.Replace("<keys>","<keys><li>49</li>")));
            Reject(Doc(old+old));
            Reject(Doc(old,calls:order.Replace(">3<",">9<")));
            Reject(Doc(old,calls:order.Replace(">49<",">OrbitalGas<")));
            Reject(Doc(old,calls:order.Replace(">49<",">20001<")));
            Reject(Doc(old.Replace("</loadout>","<li>20001</li></loadout>")));
            var one=Doc(old);
            Require(migrate(one)==5&&migrate(one)==0,"single vehicle token and repeat load");
            Require(one.SelectSingleNode("game/maps/seafFactoryId").InnerText=="49"&&
                one.SelectNodes("game/maps/curJob/targetB[.='(49, 0, 0)']").Count==2&&
                one.SelectNodes("game/maps/curJob/targetB[.='(20001, 0, 0)']").Count==1&&
                one.SelectSingleNode("game/components/li/contracts/li/sentryReadyTicks/values/li").InnerText=="0","job or cooldown changed");
            if(Enum.IsDefined(typeof(K),(K)49)){
                var plain=Doc(native,"","");string before=plain.OuterXml;
                Require(migrate(plain)==0&&plain.OuterXml==before,"native stock save changed");
                var hybrid=Doc(old+native,order+order.Replace(">3<",">4<").Replace(">49<",">OrbitalGas<"));
                Require(migrate(hybrid)==5&&hybrid.OuterXml.Contains("<kind>OrbitalGas</kind>")&&
                    hybrid.OuterXml.Contains(native),"native and legacy contracts intermixed");
            }
            LogLine("Registry checks passed. Synthetic single-vehicle, repeat load, ownership, stale reference and ambiguity cases.");
        }
    }
}
