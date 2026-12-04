using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using SteelSeas.Core;
using SteelSeas.Data;
using SteelSeas.UI;
namespace SteelSeas.Diagnostics {
public class ScopeRegression : MonoBehaviour {

public static void Boot() {
 if (Array.IndexOf(System.Environment.GetCommandLineArgs(), "-scope-regression") < 0) return;
 var go = new GameObject("ScopeRegression"); DontDestroyOnLoad(go); go.AddComponent<ScopeRegression>();
}
IEnumerator Start() {
 yield return null;
 GameSessionSettings.EnsureInstance().SelectedScenarioId = "DenmarkStrait_1941";
 foreach(var faction in new[]{Faction.German,Faction.British}) {
 GameSessionSettings.EnsureInstance().PlayerFaction=faction;
 SceneManager.LoadScene("DenmarkStraitBattle"); yield return null; yield return null;
 var tm=TurnManager.Instance; var hud=FindFirstObjectByType<BattleHudUI>();
 if (tm==null || hud==null) { Fail("missing battle"); yield break; }
 var cam=tm.CameraRig;
 if(EventSystem.current==null || EventSystem.current.sendNavigationEvents) {Fail("Enter still routed to UI");yield break;}
 cam.SetBinocularMode(true); yield return null; yield return null; yield return null;
 var ship=tm.SelectedPlayerShip;
 if(DemoPlatform.TouchControls) {
  if(Cursor.lockState!=CursorLockMode.None || FindFirstObjectByType<SafeAreaLayout>()==null || GameSessionSettings.GetChineseFont()==null) {Fail("mobile cursor, safe area or font");yield break;}
  GameObject.Find("MobileShip2").GetComponent<Button>().onClick.Invoke();
  if(tm.SelectedPlayerShip==ship){Fail("mobile ship switch");yield break;}
  GameObject.Find("MobileShip1").GetComponent<Button>().onClick.Invoke();
  var oldTarget=cam.AimTargetShip;
  GameObject.Find("MobileTarget").GetComponent<Button>().onClick.Invoke();
  if(cam.AimTargetShip==oldTarget){Fail("mobile target switch");yield break;}
  GameObject.Find("MobileTarget").GetComponent<Button>().onClick.Invoke();
  float oldBearing=ship.CurrentOrder.aimBearingOffsetDeg,oldRange=ship.CurrentOrder.rangeOffsetMeters;
  cam.DragMobile(new Vector2(40,20));
  if(ship.CurrentOrder.aimBearingOffsetDeg==oldBearing || ship.CurrentOrder.rangeOffsetMeters==oldRange) {Fail("mobile aim drag");yield break;}
  float pausedBearing=ship.CurrentOrder.aimBearingOffsetDeg,pausedRange=ship.CurrentOrder.rangeOffsetMeters;
  GameObject.Find("MobilePause").GetComponent<Button>().onClick.Invoke();
  cam.DragMobile(new Vector2(100,100));
  if(Time.timeScale!=0 || ship.CurrentOrder.aimBearingOffsetDeg!=pausedBearing || ship.CurrentOrder.rangeOffsetMeters!=pausedRange){Fail("mobile pause aim freeze");yield break;}
  GameObject.Find("Resume").GetComponent<Button>().onClick.Invoke();
  if(Time.timeScale<0.9f){Fail("mobile resume");yield break;}
  GameObject.Find("MobileFire").GetComponent<Button>().onClick.Invoke();
  Debug.Log("MOBILE_REGRESSION PASS ship/target switches, touch aim, pause/resume, free cursor, safe area, font");
 } else typeof(BattleHudUI).GetMethod("ToggleFireAuthorization",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(hud,null);
 float until=Time.realtimeSinceStartup+10;
 bool fired=false;
 while(Time.realtimeSinceStartup<until){
 foreach(var line in tm.BattleLog) if(line.Contains(ship.Spec.displayNameCN+" 向 ")) fired=true;
 if(fired) break; yield return null;
 }
 if(!fired){Fail("no realtime player salvo");yield break;}
 bool anyReloading = false;
 foreach (var t in ship.Turrets) if (t.ReloadRemainingSeconds > 1f) anyReloading = true;
 if(!anyReloading){Fail("turret reload did not start after realtime fire");yield break;}
 // Verify 2-stage Torpedo Tube Arm -> Fire on torpedo-equipped ship (PrinzEugen / Norfolk)
 foreach (var ps in tm.PlayerShips)
 {
     if (ps.Spec.torpedoTubesPerBroadside > 0 && ps.TorpedoSalvosRemaining > 0)
     {
         tm.SelectPlayerShip(tm.PlayerShips.IndexOf(ps));
         yield return null;
         string s1 = tm.TriggerOrLaunchPlayerTorpedoes();
         if (ps.TorpedoState != TorpedoTubeState.ArmedAiming) { Fail("torpedo 1st press did not arm: " + s1); yield break; }
         tm.CancelPlayerTorpedoArming();
         if (ps.TorpedoState != TorpedoTubeState.Unarmed) { Fail("torpedo cancel failed"); yield break; }
         break;
     }
 }
 Debug.Log("SCOPE_REGRESSION PASS "+faction+" realtime fire, reload timer, 2-stage torpedo arm, UI routing");
 }
 // Multi-scenario & 5-nation campaign smoke check (Stage 1 solo Graf Spee + Stage 4 US vs France)
 foreach (var check in new[] { ("RiverPlate_1939", Faction.German), ("Casablanca_1942", Faction.American), ("Calabria_1940", Faction.Italian), ("NorthCape_1943", Faction.German) })
 {
     var s = GameSessionSettings.EnsureInstance();
     s.SelectedScenarioId = check.Item1;
     s.PlayerFaction = check.Item2;
     SceneManager.LoadScene("DenmarkStraitBattle"); yield return null; yield return null;
     var tm2 = TurnManager.Instance;
     if (tm2 == null || tm2.AllShips.Count < 3 || tm2.SelectedPlayerShip == null || tm2.SelectedEnemyTarget == null)
     { Fail("campaign scenario load failed: " + check.Item1); yield break; }
 }
 Debug.Log("CAMPAIGN_REGRESSION PASS 5-nation multi-scenario check");

 // Verify BattleEnded immediately exits binoculars, unlocks & shows cursor, and leaves EndRestart / EndMenu cleanly raycast-clickable!
 var endTm = TurnManager.Instance;
 if (endTm != null && endTm.CameraRig != null)
 {
     endTm.CameraRig.SetBinocularMode(true);
     yield return null;
     endTm.TriggerPlayerRetreat();
     yield return null;
     yield return null;
     if (endTm.CameraRig.IsBinocularMode) { Fail("battle end left binoculars active"); yield break; }
     if (Cursor.lockState != CursorLockMode.None || !Cursor.visible) { Fail("battle end cursor still locked/hidden"); yield break; }
     var endPanel = GameObject.Find("EndPanel");
     if (endPanel == null || !endPanel.activeInHierarchy) { Fail("EndPanel not active"); yield break; }
     foreach (var btnName in new[] { "EndRestart", "EndMenu" })
     {
         var btnGo = GameObject.Find(btnName);
         var btn = btnGo != null ? btnGo.GetComponent<Button>() : null;
         if (btn == null || !btn.gameObject.activeInHierarchy || !btn.interactable)
         { Fail("EndPanel button missing/inactive: " + btnName); yield break; }
         var rt = btnGo.GetComponent<RectTransform>();
         Vector3[] corners = new Vector3[4];
         rt.GetWorldCorners(corners);
         Vector2 screenCenter = (corners[0] + corners[2]) * 0.5f;
         var results = new System.Collections.Generic.List<RaycastResult>();
         EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = screenCenter }, results);
         bool hitBtn = results.Count > 0 && (results[0].gameObject == btnGo || results[0].gameObject.transform.IsChildOf(btnGo.transform));
         if (!hitBtn) { Fail("EndPanel button blocked by raycast: " + btnName + " top=" + (results.Count > 0 ? results[0].gameObject.name : "none")); yield break; }
     }
     Debug.Log("END_PANEL_REGRESSION PASS cursor unlocked, binoculars exited, EndRestart & EndMenu raycast-clickable");
 }

 Debug.Log("SCOPE_REGRESSION ALL PASSED"); Application.Quit(0);
}
void Fail(string s){Debug.LogError("SCOPE_REGRESSION FAIL "+s);Application.Quit(1);}
}}
