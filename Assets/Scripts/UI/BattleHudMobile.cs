using UnityEngine;
using UnityEngine.UI;
using SteelSeas.Core;
using SteelSeas.Data;
using SteelSeas.CameraSystem;

namespace SteelSeas.UI
{
    public partial class BattleHudUI
    {
        private GameObject _mobilePanel;
        private Text _mobileStatus;
        private void SetPaused(bool paused)
        {
            _isPaused = paused;
            if (_pausePanel != null) _pausePanel.SetActive(paused);
            Time.timeScale = paused ? 0f : 1f;
            if (paused) NavalCameraRig.RestoreCursor();
            if (_mobilePanel != null) UpdateMobileHud();
        }
        private void BuildMobileHud(GameObject canvas)
        {
            canvas.transform.Find("ShipPanel").gameObject.SetActive(false);
            canvas.transform.Find("GunneryPanel").gameObject.SetActive(false);
            canvas.transform.Find("CombatLog").gameObject.SetActive(false);
            _mobilePanel = CreatePanel("MobileOrders", canvas.transform, new Color(0.04f,0.08f,0.12f,0.92f));
            var rt = (RectTransform)_mobilePanel.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f,0);
            rt.pivot = new Vector2(0.5f,0);
            rt.sizeDelta = new Vector2(1920,232);
            rt.anchoredPosition = new Vector2(0,8);
            _mobilePanel.transform.SetSiblingIndex(_pausePanel.transform.GetSiblingIndex());
            _mobileStatus = CreateText("MobileStatus",rt,"",22,FontStyle.Bold,Color.white,
                new Vector2(0,1),new Vector2(1,1),new Vector2(0,-8),new Vector2(-28,36));
            var b = new Vector2(140,76);
            bool multiFleet = _tm.PlayerShips.Count > 2;
            MobileButton("MobileShip1", multiFleet ? "◀ 上一舰" : "1号舰", 12, -54, b,
                () => { if (_tm.PlayerShips.Count > 2) _tm.CyclePlayerShip(-1); else _tm.SelectPlayerShip(0); });
            var mShip2 = MobileButton("MobileShip2",
                multiFleet ? "下一舰 ▶" : (_tm.PlayerShips.Count > 1 ? "2号舰" : "单舰出击"),
                160, -54, b,
                () => { if (_tm.PlayerShips.Count > 2) _tm.CyclePlayerShip(1); else _tm.SelectPlayerShip(1); });
            if (_tm.PlayerShips.Count < 2)
            {
                mShip2.color = new Color(0.14f, 0.16f, 0.19f, 0.65f);
                mShip2.GetComponent<Button>().interactable = false;
            }
            MobileButton("MobileTarget","切换目标",308,-54,new Vector2(180,76),CycleEnemyTarget);
            MobileButton("MobileScope","开镜 / 收镜",496,-54,new Vector2(180,76),()=>_camRig.ToggleBinocularMode());
            MobileButton("MobileAmmo","弹药",684,-54,new Vector2(180,76),()=>{
                var s=_tm.SelectedPlayerShip;
                if(s!=null && _tm.CurrentPhase!=TurnPhase.BattleEnded) s.CurrentOrder.ammoType=s.CurrentOrder.ammoType==AmmoType.AP?AmmoType.HE:AmmoType.AP;
            },out _btnAmmoLabel);
            MobileButton("MobileSalvo","齐射模式",872,-54,new Vector2(180,76),()=>{
                var s=_tm.SelectedPlayerShip;
                if(s!=null && _tm.CurrentPhase!=TurnPhase.BattleEnded) s.CurrentOrder.salvoMode=s.CurrentOrder.salvoMode==SalvoMode.FullSalvo?SalvoMode.HalfSalvo:SalvoMode.FullSalvo;
            },out _btnSalvoLabel);
            _btnDcpBg=MobileButton("MobileDCP","损管",1060,-54,new Vector2(210,76),()=>{
                _tm.ActivatePlayerDamageControl();
            },out _btnDcpLabel);
            MobileButton("MobileZoomOut","缩小",1278,-54,new Vector2(110,76),()=>_camRig.ZoomMobile(-50));
            MobileButton("MobileZoomIn","放大",1396,-54,new Vector2(110,76),()=>_camRig.ZoomMobile(50));
            _btnFireBg=MobileButton("MobileFire","▶ 主炮开火",1514,-54,new Vector2(390,76),ToggleFireAuthorization,out _btnFireLabel);
            MobileButton("MobilePort","左舵 -15°",12,-140,b,()=>AdjustHeading(-15));
            MobileButton("MobileStbd","右舵 +15°",160,-140,b,()=>AdjustHeading(15));
            MobileButton("MobileSlow","减速",308,-140,b,()=>AdjustThrottle(-1));
            MobileButton("MobileFast","加速",456,-140,b,()=>AdjustThrottle(1));
            MobileButton("MobileRangeDown","射距 -100m",604,-140,new Vector2(180,76),()=>AdjustRangeOffset(-100));
            MobileButton("MobileRangeUp","射距 +100m",792,-140,new Vector2(180,76),()=>AdjustRangeOffset(100));
            MobileButton("MobileAimLeft","提前角 -0.22°",980,-140,new Vector2(180,76),()=>AdjustBearingOffset(-0.22f));
            MobileButton("MobileAimRight","提前角 +0.22°",1168,-140,new Vector2(180,76),()=>AdjustBearingOffset(0.22f));
            MobileButton("MobileSkipCamera","返回本舰",1356,-140,new Vector2(150,76),()=>_camRig.CancelShellFollow());
            _btnEndTurnBg=MobileButton("MobileConfirm","倍速: 1x",1514,-140,new Vector2(192,76),()=>{_tm.CycleTimeCompression();},out _btnSpeedLabel);
            MobileButton("MobileFollow","追踪落点",1712,-140,new Vector2(192,76),()=>{_tm.FollowLatestPlayerShell();});

            // Compact non-overlapping Tactical Consumables & Escort Assist strip above right side of MobileOrders
            var tacStrip = CreatePanel("MobileTacticalStrip", _mobilePanel.transform, new Color(0.04f, 0.08f, 0.12f, 0.90f));
            var tsRt = (RectTransform)tacStrip.transform;
            tsRt.anchorMin = tsRt.anchorMax = new Vector2(1, 1);
            tsRt.pivot = new Vector2(1, 0);
            tsRt.anchoredPosition = new Vector2(-12, 8);
            tsRt.sizeDelta = new Vector2(920, 68);
            _btnTorpBg = CreateSmallBtn("MobileTorp", tacStrip.transform, "鱼雷", new Vector2(8, -6), new Vector2(220, 56), ToggleTorpedoOrder, out _btnTorpLabel);
            _btnTorpLabel.fontSize = 20;
            _btnReconBg = CreateSmallBtn("MobileRecon", tacStrip.transform, "侦察机", new Vector2(236, -6), new Vector2(220, 56), ToggleReconOrder, out _btnReconLabel);
            _btnReconLabel.fontSize = 20;
            _btnSmokeBg = CreateSmallBtn("MobileSmoke", tacStrip.transform, "烟幕", new Vector2(464, -6), new Vector2(216, 56), ToggleSmokeOrder, out _btnSmokeLabel);
            _btnSmokeLabel.fontSize = 20;
            _btnAssistBg = CreateSmallBtn("MobileAssist", tacStrip.transform, "友舰协同:开", new Vector2(688, -6), new Vector2(224, 56), ToggleFriendlyAssist, out _btnAssistLabel);
            _btnAssistLabel.fontSize = 20;
            var pause=CreateSmallBtn("MobilePause",canvas.transform,"暂停",new Vector2(16,-16),new Vector2(166,84),()=>SetPaused(true));
            pause.GetComponentInChildren<Text>().fontSize=26;
            pause.transform.SetSiblingIndex(_pausePanel.transform.GetSiblingIndex());
            _binoHintText.text="单指拖动画面校准方位和射距  |  双指张合变倍  |  点击授权开火，再确认本轮命令";
            _binoHintText.fontSize=22;
            _subtitleText.fontSize=24;
            _subtitleText.rectTransform.anchoredPosition=new Vector2(0,270);
            CenterMobileModal((RectTransform)_pausePanel.transform,800,860);
            string[] names={"Resume","ToggleFS","Retreat","Restart","ToMenu","QuitGame"};
            for(int i=0;i<names.Length;i++)
            {
                var button=(RectTransform)_pausePanel.transform.Find(names[i]);
                button.anchoredPosition=new Vector2(40,-92-i*112);
                button.sizeDelta=new Vector2(720,90);
                button.GetComponentInChildren<Text>().fontSize=26;
            }
            _pausePanel.transform.Find("ToggleFS").gameObject.SetActive(false);
            CenterMobileModal((RectTransform)_endPanel.transform,1120,860);
            foreach(var button in _endPanel.GetComponentsInChildren<Button>(true))
            {
                var brt=(RectTransform)button.transform;
                brt.anchorMin=brt.anchorMax=brt.pivot=new Vector2(0.5f,0f);
                brt.sizeDelta=new Vector2(420,86);
                brt.anchoredPosition=new Vector2(button.name=="EndRestart"?-230:230,28);
                button.GetComponentInChildren<Text>().fontSize=24;
            }
        }
        private static void CenterMobileModal(RectTransform rt,float width,float height)
        {
            rt.anchorMin=rt.anchorMax=rt.pivot=new Vector2(0.5f,0.5f);
            rt.anchoredPosition=Vector2.zero; rt.sizeDelta=new Vector2(width,height);
        }
        private Image MobileButton(string name,string label,float x,float y,Vector2 size,UnityEngine.Events.UnityAction action)
            =>MobileButton(name,label,x,y,size,action,out _);
        private Image MobileButton(string name,string label,float x,float y,Vector2 size,UnityEngine.Events.UnityAction action,out Text text)
        {
            var image=CreateSmallBtn(name,_mobilePanel.transform,label,new Vector2(x,y),size,action,out text);
            text.fontSize=22; return image;
        }
        private void UpdateMobileHud()
        {
            if(_mobilePanel==null) return;
            _mobilePanel.SetActive(!_isPaused && _tm.CurrentPhase!=TurnPhase.BattleEnded);
            var s=_tm.SelectedPlayerShip;
            if(s==null) return;
            string fb = s.LastSalvoFeedback != null ? $" | 上轮:{s.LastSalvoFeedback.spottingAdviceCN}" : "";
            _mobileStatus.text=$"{s.Spec.displayNameCN} | 乘员 {s.Damage.ActiveCrew}/{s.Damage.TotalCrew} | {s.CurrentSpeedKnots:0}kn {s.Kinematics.HeadingDeg:000}°→{s.CurrentOrder.targetHeadingDeg:000}° | 修距 {s.CurrentOrder.rangeOffsetMeters:+0;-0;0}m 提前 {s.CurrentOrder.aimBearingOffsetDeg:+0.00;-0.00;0.00}°{fb}";
            var tgt = _tm.SelectedEnemyTarget;
            Vector3? aimPt = tgt != null ? s.ComputeAimWorldPoint(tgt, out _) : (Vector3?)null;
            int rdy = s.GetReadyTurretCount(aimPt);
            float minRel = s.GetMinReloadRemaining();
            _btnFireLabel.text = rdy > 0 ? $"▶ 主炮开火 ({rdy}/{s.Turrets.Length})" : (minRel > 0.05f ? $"装填中 {minRel:0.0}s" : "请转射界");
            if (_btnSpeedLabel != null) _btnSpeedLabel.text = $"倍速: {_tm.CurrentTimeScaleLabel}";
        }
    }
}
