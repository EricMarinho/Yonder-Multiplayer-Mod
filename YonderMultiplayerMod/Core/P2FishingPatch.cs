using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
	public static class P2FishingPatch
	{
		public static PlayerController CurrentFisher = null;

		private static PlayerController _savedInstance = null;

		private static bool _patched = false;

		private static readonly object _lock = new object();

		private static FieldInfo _instanceField = null;

		internal static bool _inEndCheck = false;

		private static int _lastBreakFrame = -1;

		private static string _lastBreakKey = "";

		internal static bool _fixedTickFreePass = false;

		private static System.Reflection.MethodInfo _animUpdateMethod = null;

		private static bool _animUpdateTried = false;

		public static void EnsurePatched()
		{
			try
			{
				lock (_lock)
				{
					if (_patched)
					{
						return;
					}
					try
					{
						_instanceField = typeof(PlayerController).GetField("instance", BindingFlags.Static | BindingFlags.Public);
					}
					catch
					{
						_instanceField = null;
					}
					Harmony harmony = new Harmony("com.seuusuario.yondermultiplayer.p2fishing");
					try
					{
						PatchCoordinator.EnsureAssemblyPatched(harmony);
					}
					catch (Exception ex)
					{
						try
						{
							Debug.Log("[YonderMultiplayerMod] P2FishingPatch PatchAll failed: " + ex.GetType().Name + ": " + ex.Message);
						}
						catch
						{
						}
						try
						{
							PatchCoordinator.EnsureAssemblyPatched(harmony);
						}
						catch
						{
						}
					}
					_patched = true;
					try
					{
						Debug.Log("[YonderMultiplayerMod] P2FishingPatch Harmony patches applied");
					}
					catch
					{
					}
				}
			}
			catch
			{
			}
		}

		internal static bool IsP2Fisher(PlayerController pc)
		{
			try
			{
				if ((object)pc == null)
				{
					return false;
				}
				if ((object)CurrentFisher == null)
				{
					return false;
				}
				return (object)pc == CurrentFisher && P2InputGuard.IsP2Instance(pc);
			}
			catch
			{
				return false;
			}
		}

		internal static bool IsFisherP2()
		{
			try
			{
				if ((object)CurrentFisher == null)
				{
					return false;
				}
				bool isP2 = false;
				try { isP2 = P2InputGuard.IsP2Instance(CurrentFisher); } catch { isP2 = false; }
				if (!isP2)
				{
					try
					{
						PlayerController p2 = null;
						try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
						if (!ReferenceEquals(p2, null) && ReferenceEquals(CurrentFisher, p2)) isP2 = true;
					}
					catch { }
				}
				return isP2;
			}
			catch
			{
				return false;
			}
		}

		internal static bool IsFisherP1()
		{
			try
			{
				if ((object)CurrentFisher == null)
				{
					return false;
				}
				if (IsFisherP2())
				{
					return false;
				}
				return true;
			}
			catch
			{
				return false;
			}
		}

		internal static void RotatedP2FishingStick(float mx, float my, out float ox, out float oy)
		{
			ox = mx;
			oy = my;
			try
			{
				Transform p1t = null;
				Transform p2t = null;
				try
				{
					CameraController cc = CameraController.instance;
					if (!ReferenceEquals(cc, null))
					{
						CameraRig rig = cc.GetActiveCameraObject();
						if (!ReferenceEquals(rig, null)) p1t = rig.cameraTransform;
					}
				}
				catch { p1t = null; }
				try { p2t = SplitScreen.GetP2CameraTransform(); } catch { p2t = null; }
				if (ReferenceEquals(p1t, null) || ReferenceEquals(p2t, null)) return;
				Vector3 f1 = Vector3.zero;
				Vector3 f2 = Vector3.zero;
				try { f1 = p1t.forward; } catch { return; }
				try { f2 = p2t.forward; } catch { return; }
				f1.y = 0f;
				f2.y = 0f;
				if (f1.sqrMagnitude < 0.0001f || f2.sqrMagnitude < 0.0001f) return;
				float yaw1 = 0f;
				float yaw2 = 0f;
				try { yaw1 = Mathf.Atan2(f1.x, f1.z); } catch { return; }
				try { yaw2 = Mathf.Atan2(f2.x, f2.z); } catch { return; }
				float d = yaw2 - yaw1;
				float c = 1f;
				float s = 0f;
				try { c = Mathf.Cos(d); } catch { c = 1f; }
				try { s = Mathf.Sin(d); } catch { s = 0f; }
				ox = mx * c + my * s;
				oy = -mx * s + my * c;
			}
			catch { ox = mx; oy = my; }
		}

		internal static void SetFisher(PlayerController pc)
		{
			try
			{
				CurrentFisher = pc;
			}
			catch
			{
			}
			try
			{
				string arg = "null";
				try
				{
					if ((object)pc != null && (object)pc.gameObject != null)
					{
						arg = pc.gameObject.name;
					}
				}
				catch
				{
				}
				Debug.Log(string.Format("[YonderMultiplayerMod] Fishing fisher set to {0} id={1}", arg, ((object)pc != null) ? pc.GetInstanceID() : 0));
			}
			catch
			{
			}
		}

		internal static void ClearFisher()
		{
			try
			{
				if ((object)CurrentFisher != null)
				{
					Debug.Log(string.Format("[YonderMultiplayerMod] Fishing fisher cleared was {0}", CurrentFisher.GetInstanceID()));
				}
			}
			catch
			{
			}
			try
			{
				CurrentFisher = null;
			}
			catch
			{
			}
			try
			{
				_savedInstance = null;
			}
			catch
			{
			}
		}

		internal static bool IsFishingActive()
		{
			try
			{
				if (GameController.instance == null)
				{
					return false;
				}
				return GameController.instance.HasActiveEventSequence(EventSequence.EventSequenceType.PLAYER_FISHING);
			}
			catch
			{
				return false;
			}
		}

		internal static void RunAnimUpdate(PlayerController pc)
		{
			try
			{
				if (!_animUpdateTried)
				{
					_animUpdateTried = true;
					try { _animUpdateMethod = typeof(PlayerController).GetMethod("AnimUpdate", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _animUpdateMethod = null; }
				}
				if (ReferenceEquals(_animUpdateMethod, null)) return;
				try { _animUpdateMethod.Invoke(pc, null); } catch { }
			}
			catch { }
		}

		public static void TickFisherCamera()
		{
			try
			{
				bool fishing = false;
				try { fishing = IsFishingActive(); } catch { fishing = false; }
				if (!fishing) return;
				if ((object)CurrentFisher == null) return;
				// CameraController.instance owns P1's camera. Driving it while
				// P2 is the fisher steals/fights P1's camera (P1 stiff). P2 has
				// its own camera path (SplitScreen.LateTickP2), so only drive
				// here for a P1 fisher.
				bool p2Fisher = false;
				try { p2Fisher = IsFisherP2(); } catch { p2Fisher = false; }
				if (p2Fisher) return;
				CameraController cc = null;
				try { cc = CameraController.instance; } catch { cc = null; }
				if (ReferenceEquals(cc, null)) return;
				InputController ic = null;
				try { ic = InputController.instance; } catch { ic = null; }
				if (ReferenceEquals(ic, null)) return;
				bool paused = false;
				try { if ((object)TimeController.instance != null) paused = TimeController.instance.IsGamePaused(); } catch { paused = false; }
				if (paused) return;
				float rx = 0f;
				float ry = 0f;
				try { rx = ic.PollInput_CameraRotateX(); } catch { rx = 0f; }
				try { ry = ic.PollInput_CameraRotateY(); } catch { ry = 0f; }
				try
				{
					if (!ic.GetCameraSmoothMode())
					{
						rx *= 8f;
						ry *= 8f;
					}
				}
				catch { }
				try { cc.GameCamera_RotateCameraX(rx); } catch { }
				try { cc.GameCamera_RotateCameraY(ry); } catch { }
			}
			catch { }
		}

		public static void TickP1DriveWhileP2Fishing()
		{
			try
			{
				bool fishing = false;
				try { fishing = IsFishingActive(); } catch { fishing = false; }
				if (!fishing) return;
				if ((object)CurrentFisher == null) return;
				bool p2Fisher = false;
				try { p2Fisher = IsFisherP2(); } catch { p2Fisher = false; }
				if (!p2Fisher) return;
				PlayerController p1 = null;
				try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
				if ((object)p1 == null) return;
				if (ReferenceEquals(p1, CurrentFisher)) return;
				float mx = 0f;
				float my = 0f;
				try { if (Plugin.P1SourceStatic != null) mx = Plugin.P1SourceStatic.MoveX(); } catch { mx = 0f; }
				try { if (Plugin.P1SourceStatic != null) my = Plugin.P1SourceStatic.MoveY(); } catch { my = 0f; }
				try { mx = Mathf.Clamp(mx, -1f, 1f); my = Mathf.Clamp(my, -1f, 1f); } catch { }
				try { p1.Action_SetHorVertAxis(mx, my); } catch { }
				bool jump = false;
				try { if (Plugin.P1SourceStatic != null) jump = Plugin.P1SourceStatic.JumpDown(); } catch { jump = false; }
				if (jump) { try { if (!ReferenceEquals(p1.loco, null)) p1.loco.QueueJump(); } catch { } }
			}
			catch { }
		}

		internal static bool TrySwapIn()
		{
			try
			{
				if ((object)CurrentFisher == null)
				{
					return false;
				}
				if (!IsFishingActive())
				{
					ClearFisher();
					return false;
				}
				if (_instanceField == null)
				{
					try
					{
						_instanceField = typeof(PlayerController).GetField("instance", BindingFlags.Static | BindingFlags.Public);
					}
					catch
					{
						_instanceField = null;
					}
					if (_instanceField == null)
					{
						return false;
					}
				}
				PlayerController playerController = null;
				try
				{
					playerController = (PlayerController)_instanceField.GetValue(null);
				}
				catch
				{
					playerController = null;
				}
				if ((object)playerController == null)
				{
					try
					{
						playerController = PlayerRegistry.P1;
					}
					catch
					{
						playerController = null;
					}
				}
				if ((object)playerController == CurrentFisher)
				{
					return false;
				}
				_savedInstance = playerController;
				try
				{
					_instanceField.SetValue(null, CurrentFisher);
				}
				catch
				{
					return false;
				}
				return true;
			}
			catch
			{
				return false;
			}
		}

		internal static bool IsFishingEndPlayingWithQueue(PlayerController pc)
		{
			if (_inEndCheck)
			{
				return false;
			}
			try
			{
				if ((object)pc == null)
				{
					return false;
				}
				_inEndCheck = true;
				Animation animation = null;
				try
				{
					FieldInfo field = typeof(PlayerController).GetField("anim", BindingFlags.Instance | BindingFlags.NonPublic);
					if (field != null)
					{
						animation = field.GetValue(pc) as Animation;
					}
					if ((object)animation == null)
					{
						try
						{
							animation = pc.GetComponentInChildren<Animation>();
						}
						catch
						{
							animation = null;
						}
					}
				}
				catch
				{
					animation = null;
				}
				if ((object)animation != null)
				{
					try
					{
						foreach (AnimationState item in animation)
						{
							if ((object)item == null)
							{
								continue;
							}
							string text = "";
							try
							{
								text = item.name;
							}
							catch
							{
								text = "";
							}
							if (string.IsNullOrEmpty(text) || text.IndexOf("Fishing_End") < 0)
							{
								continue;
							}
							bool flag = false;
							try
							{
								flag = item.enabled;
							}
							catch
							{
								flag = false;
							}
							float num = 0f;
							try
							{
								num = item.weight;
							}
							catch
							{
								num = 0f;
							}
							if (flag && num > 0.01f)
							{
								bool flag2 = false;
								try
								{
									flag2 = animation.IsPlaying(text);
								}
								catch
								{
									flag2 = false;
								}
								if (flag2)
								{
									return true;
								}
							}
						}
					}
					catch
					{
					}
				}
			}
			catch
			{
			}
			finally
			{
				try
				{
					_inEndCheck = false;
				}
				catch
				{
				}
			}
			return false;
		}

		internal static void LogStep(string stepName, Event_PlayerFishing epf)
		{
			try
			{
				bool flag = false;
				try
				{
					flag = (object)CurrentFisher != null && P2InputGuard.IsP2Instance(CurrentFisher);
				}
				catch
				{
					flag = false;
				}
				string text = "null";
				try
				{
					if ((object)CurrentFisher != null && (object)CurrentFisher.gameObject != null)
					{
						text = CurrentFisher.gameObject.name;
					}
				}
				catch
				{
					text = "exc";
				}
				int num = 0;
				try
				{
					if ((object)CurrentFisher != null)
					{
						num = CurrentFisher.GetInstanceID();
					}
				}
				catch
				{
					num = 0;
				}
				bool flag2 = false;
				try
				{
					flag2 = IsFishingActive();
				}
				catch
				{
					flag2 = false;
				}
				string text2 = "";
				try
				{
					if (GameController.instance != null)
					{
						text2 = GameController.instance.GetGamePhase().ToString();
					}
				}
				catch
				{
					text2 = "exc";
				}
				string text3 = "na";
				try
				{
					if ((object)epf != null && epf.sequenceStep != null)
					{
						text3 = string.Format("curStep={0} max={1} timer={2:F2} hold={3} finished={4} firstTick={5}", epf.sequenceStep.GetCurrentStepNum(), epf.sequenceStep.GetMaxStepNum(), epf.sequenceStep.StepTimer, "?", epf.sequenceStep.IsFinished(), epf.sequenceStep.IsFirstTick());
					}
				}
				catch
				{
					text3 = "exc";
				}
				bool flag3 = false;
				bool flag4 = false;
				bool flag5 = false;
				bool flag6 = false;
				bool flag7 = false;
				string text4 = "na";
				string text5 = "null";
				float num2 = -999f;
				float num3 = -999f;
				int num4 = -1;
				string text6 = "null";
				string text7 = "null";
				string text8 = "null";
				try
				{
					if ((object)epf != null)
					{
						FieldInfo field = typeof(Event_PlayerFishing).GetField("bFishHooked", BindingFlags.Instance | BindingFlags.NonPublic);
						FieldInfo field2 = typeof(Event_PlayerFishing).GetField("bFishStaminaWeary", BindingFlags.Instance | BindingFlags.NonPublic);
						FieldInfo field3 = typeof(Event_PlayerFishing).GetField("bStop", BindingFlags.Instance | BindingFlags.NonPublic);
						FieldInfo field4 = typeof(Event_PlayerFishing).GetField("bReturnFromPopup", BindingFlags.Instance | BindingFlags.NonPublic);
						FieldInfo field5 = typeof(Event_PlayerFishing).GetField("bFishIsFighting", BindingFlags.Instance | BindingFlags.NonPublic);
						FieldInfo field6 = typeof(Event_PlayerFishing).GetField("harvestFishType", BindingFlags.Instance | BindingFlags.NonPublic);
						FieldInfo field7 = typeof(Event_PlayerFishing).GetField("engagedActor", BindingFlags.Instance | BindingFlags.NonPublic);
						FieldInfo field8 = typeof(Event_PlayerFishing).GetField("castTimer", BindingFlags.Instance | BindingFlags.NonPublic);
						FieldInfo field9 = typeof(Event_PlayerFishing).GetField("staminaLife", BindingFlags.Instance | BindingFlags.NonPublic);
						FieldInfo field10 = typeof(Event_PlayerFishing).GetField("fishPool", BindingFlags.Instance | BindingFlags.NonPublic);
						FieldInfo field11 = typeof(Event_PlayerFishing).GetField("OnFishingStarted", BindingFlags.Instance | BindingFlags.Public);
						FieldInfo field12 = typeof(Event_PlayerFishing).GetField("OnFishingEnded", BindingFlags.Instance | BindingFlags.Public);
						FieldInfo field13 = typeof(Event_PlayerFishing).GetField("OnCaughtFish", BindingFlags.Instance | BindingFlags.Public);
						if (field != null)
						{
							try
							{
								flag3 = (bool)field.GetValue(epf);
							}
							catch
							{
							}
						}
						if (field2 != null)
						{
							try
							{
								flag4 = (bool)field2.GetValue(epf);
							}
							catch
							{
							}
						}
						if (field3 != null)
						{
							try
							{
								flag5 = (bool)field3.GetValue(epf);
							}
							catch
							{
							}
						}
						if (field4 != null)
						{
							try
							{
								flag6 = (bool)field4.GetValue(epf);
							}
							catch
							{
							}
						}
						if (field5 != null)
						{
							try
							{
								flag7 = (bool)field5.GetValue(epf);
							}
							catch
							{
							}
						}
						if (field6 != null)
						{
							try
							{
								text4 = field6.GetValue(epf).ToString();
							}
							catch
							{
								text4 = "exc";
							}
						}
						if (field7 != null)
						{
							try
							{
								object value = field7.GetValue(epf);
								text5 = ((value == null) ? "null" : (value.GetType().Name + ":" + value.ToString()));
								if (value is Actor)
								{
									try
									{
										text5 = ((Actor)value).type.ToString();
									}
									catch
									{
									}
								}
							}
							catch
							{
								text5 = "exc";
							}
						}
						if (field8 != null)
						{
							try
							{
								num2 = (float)field8.GetValue(epf);
							}
							catch
							{
								num2 = -999f;
							}
						}
						if (field9 != null)
						{
							try
							{
								num3 = (float)field9.GetValue(epf);
							}
							catch
							{
								num3 = -999f;
							}
						}
						if (field10 != null)
						{
							try
							{
								object value2 = field10.GetValue(epf);
								if (value2 is IList)
								{
									num4 = ((IList)value2).Count;
								}
								else if (value2 == null)
								{
									num4 = -1;
								}
							}
							catch
							{
								num4 = -999;
							}
						}
						if (field11 != null)
						{
							try
							{
								text6 = ((field11.GetValue(epf) == null) ? "null" : "set");
							}
							catch
							{
								text6 = "exc";
							}
						}
						if (field12 != null)
						{
							try
							{
								text7 = ((field12.GetValue(epf) == null) ? "null" : "set");
							}
							catch
							{
								text7 = "exc";
							}
						}
						if (field13 != null)
						{
							try
							{
								text8 = ((field13.GetValue(epf) == null) ? "null" : "set");
							}
							catch
							{
								text8 = "exc";
							}
						}
					}
				}
				catch
				{
				}
				Debug.Log(string.Format("[P2FishingStep] {0} cur={1} id={2} isP2={3} active={4} phase={5} {6} bHooked={7} bWeary={8} bFighting={9} bStop={10} bReturn={11} castT={12:F2} stamina={13:F2} pool={14} harvest={15} engaged={16} OnStarted={17} OnEnded={18} OnCaught={19}", stepName, text, num, flag, flag2, text2, text3, flag3, flag4, flag7, flag5, flag6, num2, num3, num4, text4, text5, text6, text7, text8));
			}
			catch (Exception ex)
			{
				try
				{
					Debug.Log("[P2FishingStep] " + stepName + " log exc: " + ex.GetType().Name + ": " + ex.Message);
				}
				catch
				{
				}
			}
		}

		internal static bool ShouldLogBreak(string key)
		{
			try
			{
				int frameCount = Time.frameCount;
				if (frameCount == _lastBreakFrame && _lastBreakKey == key)
				{
					return false;
				}
				_lastBreakFrame = frameCount;
				_lastBreakKey = key;
				return true;
			}
			catch
			{
				return true;
			}
		}

		internal static void TrySwapOut()
		{
			try
			{
				if (_instanceField == null)
				{
					return;
				}
				PlayerController playerController = null;
				try
				{
					playerController = (PlayerController)_instanceField.GetValue(null);
				}
				catch
				{
					playerController = null;
				}
				if ((object)playerController != CurrentFisher)
				{
					_savedInstance = null;
					return;
				}
				try
				{
					if ((object)CurrentFisher != null && P2InputGuard.IsP2Instance(CurrentFisher))
					{
						bool flag = false;
						try
						{
							if (GameController.instance != null)
							{
								object obj2 = null;
								try
								{
									obj2 = GameController.instance.GetGamePhase();
								}
								catch
								{
									obj2 = null;
								}
								string text = "";
								try
								{
									if (obj2 != null)
									{
										text = obj2.ToString();
									}
								}
								catch
								{
									text = "";
								}
								if (text == "POPUP")
								{
									flag = true;
								}
							}
						}
						catch
						{
							flag = false;
						}
						if (flag)
						{
							Event_PlayerFishing event_PlayerFishing = null;
							try
							{
								event_PlayerFishing = GameController.instance.GetRegisteredEventSequence(EventSequence.EventSequenceType.PLAYER_FISHING) as Event_PlayerFishing;
							}
							catch
							{
								event_PlayerFishing = null;
							}
							if ((object)event_PlayerFishing != null)
							{
								FieldInfo field = typeof(Event_PlayerFishing).GetField("bReturnFromPopup", BindingFlags.Instance | BindingFlags.NonPublic);
								bool flag2 = true;
								try
								{
									if (field != null)
									{
										flag2 = (bool)field.GetValue(event_PlayerFishing);
									}
								}
								catch
								{
									flag2 = true;
								}
								if (!flag2)
								{
									return;
								}
							}
						}
					}
				}
				catch
				{
				}
				PlayerController playerController2 = _savedInstance;
				if ((object)playerController2 == null)
				{
					try
					{
						playerController2 = PlayerRegistry.P1;
					}
					catch
					{
						playerController2 = null;
					}
				}
				if ((object)playerController2 != null)
				{
					try
					{
						_instanceField.SetValue(null, playerController2);
					}
					catch
					{
					}
				}
				_savedInstance = null;
				try
				{
					if (!IsFishingActive())
					{
						ClearFisher();
					}
				}
				catch
				{
				}
			}
			catch
			{
			}
		}
	}
	[HarmonyPatch(typeof(OBJ_WaterBody), "Interact")]
	internal static class Patch_OBJWaterBody_Interact_Fishing
	{
		static bool Prefix(OBJ_WaterBody __instance, Actor targetActor, ref bool __result)
		{
			try
			{
				if ((object)__instance == null) return true;
				if ((object)targetActor == null) return true;
				if (targetActor.type != Actor.ActorType.PLAYER) return true;
				bool isFishing = false;
				try { isFishing = P2FishingPatch.IsFishingActive(); } catch { isFishing = false; }
				if (isFishing)
				{
					__result = false;
					return false;
				}
				bool p2West = false;
				bool p1West = false;
				try { if (Input.GetKeyDown(KeyCode.Joystick2Button2)) p2West = true; } catch {}
				try { if (Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.InteractDown()) p2West = true; } catch {}
				try { if (Input.GetKeyDown(KeyCode.Joystick1Button2)) p1West = true; } catch {}
				try { if (Input.GetKeyDown(KeyCode.E)) p1West = true; } catch {}
				PlayerController fisher = null;
				if (p2West)
				{
					try { fisher = PlayerRegistry.P2; } catch { fisher = null; }
					if ((object)fisher == null)
					{
						try { if (P2InputGuard.IsP2Instance(targetActor as PlayerController)) fisher = targetActor as PlayerController; } catch {}
					}
					if ((object)fisher == null)
					{
						try { fisher = targetActor as PlayerController; if ((object)fisher != null && !P2InputGuard.IsP2Instance(fisher)) fisher = null; } catch {}
					}
				}
				else if (p1West)
				{
					try { fisher = PlayerRegistry.P1; } catch { fisher = null; }
					if ((object)fisher == null) fisher = targetActor as PlayerController;
				}
				if ((object)fisher == null)
				{
					__result = false;
					return false;
				}
				bool hasPole = false;
				try { hasPole = fisher.HasToolType(IngredientUsageClass.FISHINGPOLE); } catch { hasPole = false; }
				if (!hasPole)
				{
					try { if (fisher.GetSelectedToolClass() == IngredientUsageClass.FISHINGPOLE) hasPole = true; } catch {}
				}
				if (!hasPole)
				{
					__result = false;
					return false;
				}
				try { P2FishingPatch.SetFisher(fisher); } catch {}
				Vector3 pos = Vector3.zero;
				try { pos = fisher.GetFishingPos(); } catch
				{
					try { pos = __instance.transform.position; } catch {}
				}
				try
				{
					if ((object)GameController.instance != null)
					{
						GameController.instance.Action_PlayerFishing(__instance as Actor, pos);
					}
				} catch {}
				__result = true;
				return false;
			}
			catch
			{
				return true;
			}
		}
	}

	[HarmonyPatch(typeof(GameController), "Action_PlayerFishing")]
	internal static class Patch_GameController_Action_PlayerFishing_SeqGuard
	{
		static bool Prefix(GameController __instance, Actor engagedActor, Vector3 pos)
		{
			try
			{
				bool active = false;
				try { active = P2FishingPatch.IsFishingActive(); } catch { active = false; }
				if (active) return false;
				if ((object)P2FishingPatch.CurrentFisher == null)
				{
					try
					{
						PlayerController p1 = PlayerRegistry.P1;
						if ((object)p1 != null) P2FishingPatch.SetFisher(p1);
					} catch {}
				}
			} catch {}
			return true;
		}
	}

	[HarmonyPatch(typeof(EventSequence), "TickSequence")]
	internal static class Patch_EventSequence_TickSequence_FishingSwap
	{
		static void Prefix(EventSequence __instance)
		{
			try
			{
				if ((object)__instance == null) return;
				if (__instance.type != EventSequence.EventSequenceType.PLAYER_FISHING) return;
				P2FishingPatch.TrySwapIn();
			} catch {}
		}
		static void Postfix(EventSequence __instance)
		{
			try
			{
				if ((object)__instance == null) return;
				if (__instance.type != EventSequence.EventSequenceType.PLAYER_FISHING) return;
				P2FishingPatch.TrySwapOut();
			} catch {}
		}
	}

	[HarmonyPatch(typeof(EventSequence), "EndEvent")]
	internal static class Patch_EventSequence_EndEvent_FishingClear
	{
		static void Postfix(EventSequence __instance)
		{
			try
			{
				if ((object)__instance == null) return;
				if (__instance.type != EventSequence.EventSequenceType.PLAYER_FISHING) return;
				P2FishingPatch.ClearFisher();
			} catch {}
		}
	}

	[HarmonyPatch(typeof(Event_PlayerFishing), "SequenceStep5")]
	internal static class Patch_Event_PlayerFishing_SequenceStep5_Fisher
	{
		private static FieldInfo _bReturnField = null;
		private static bool _fieldTried = false;
		private static void EnsureField()
		{
			if (_fieldTried) return;
			_fieldTried = true;
			try { _bReturnField = typeof(Event_PlayerFishing).GetField("bReturnFromPopup", BindingFlags.Instance | BindingFlags.NonPublic); } catch { _bReturnField = null; }
		}
		static void Prefix(Event_PlayerFishing __instance)
		{
			try
			{
				EnsureField();
				P2FishingPatch.TrySwapIn();
				try
				{
					if ((object)P2FishingPatch.CurrentFisher != null && P2InputGuard.IsP2Instance(P2FishingPatch.CurrentFisher))
					{
						bool stuck = false;
						bool current = true;
						try
						{
							if (_bReturnField != null && (object)__instance != null)
							{
								object v = _bReturnField.GetValue(__instance);
								if (v is bool) { current = (bool)v; if (!current) stuck = true; }
							}
						} catch { stuck = false; }
						if (stuck)
						{
							bool anyPress = false;
							try { if (Input.GetKeyDown(KeyCode.Joystick1Button0)) anyPress = true; } catch {}
							try { if (Input.GetKeyDown(KeyCode.Joystick1Button1)) anyPress = true; } catch {}
							try { if (Input.GetKeyDown(KeyCode.Joystick1Button2)) anyPress = true; } catch {}
							try { if (Input.GetKeyDown(KeyCode.Return)) anyPress = true; } catch {}
							try { if (Input.GetKeyDown(KeyCode.Space)) anyPress = true; } catch {}
							try { if (Input.GetKeyDown(KeyCode.Joystick2Button0)) anyPress = true; } catch {}
							try { if (Input.GetKeyDown(KeyCode.Joystick2Button1)) anyPress = true; } catch {}
							try { if (Input.GetKeyDown(KeyCode.Joystick2Button2)) anyPress = true; } catch {}
							try { if (Plugin.P1SourceStatic != null && Plugin.P1SourceStatic.InteractDown()) anyPress = true; } catch {}
							try { if (Plugin.P1SourceStatic != null && Plugin.P1SourceStatic.JumpDown()) anyPress = true; } catch {}
							try { if (Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.InteractDown()) anyPress = true; } catch {}
							try { if (Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.JumpDown()) anyPress = true; } catch {}
							if (anyPress)
							{
								try { if (_bReturnField != null) _bReturnField.SetValue(__instance, true); } catch {}
							}
						}
					}
				} catch {}
			} catch {}
		}
		static void Postfix(Event_PlayerFishing __instance)
		{
			try { P2FishingPatch.TrySwapOut(); } catch {}
		}
	}

	// CAUSA RAIZ (documentada 20/09/2026, bug das quests sumindo / entrega impossível):
	// Estes 3 guards usavam GetField("quests", Instance|NonPublic), mas o campo é
	// PUBLIC (PlayerController.cs:4129 "public Quest[] quests"), então GetField retornava
	// sempre null e os Prefixes respondiam false PARA TODO MUNDO (P1 incluso). Resultado:
	// entrega travada (gates HasActive/HasQuestInQuestLog), save com 0 flags Quest_*,
	// bússola/journal normais (leem o array direto). Correção: sem reflection — P2 responde
	// pelo log do P1 (design de log compartilhado), P1 roda o original.
	[HarmonyPatch(typeof(PlayerController), "HasCompletedQuest")]
	internal static class Patch_PlayerController_HasCompletedQuest_Guard
	{
		static bool Prefix(PlayerController __instance, QuestType questType, ref bool __result)
		{
			try
			{
				int idx = (int)questType;
				if (idx < 0 || idx >= 111) { __result = false; return false; }
				if ((object)__instance == null) { __result = false; return false; }
				bool isP2 = false;
				try { isP2 = P2InputGuard.IsP2Instance(__instance); } catch { isP2 = false; }
				if (!isP2)
				{
					try
					{
						PlayerController p2 = null;
						try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
						if (!ReferenceEquals(p2, null) && ReferenceEquals(__instance, p2)) isP2 = true;
					}
					catch { }
				}
				if (isP2)
				{
					try
					{
						PlayerController p1 = PlayerRegistry.P1;
						if ((object)p1 != null && !ReferenceEquals(p1, __instance)) { __result = p1.HasCompletedQuest(questType); return false; }
					}
					catch { }
					__result = false; return false;
				}
				return true;
			}
			catch { __result = false; return false; }
		}
	}

	[HarmonyPatch(typeof(PlayerController), "HasQuestInQuestLog")]
	internal static class Patch_PlayerController_HasQuestInQuestLog_Guard
	{
		static bool Prefix(PlayerController __instance, QuestType questType, ref bool __result)
		{
			try
			{
				int idx = (int)questType;
				if (idx < 0 || idx >= 111) { __result = false; return false; }
				if ((object)__instance == null) { __result = false; return false; }
				bool isP2 = false;
				try { isP2 = P2InputGuard.IsP2Instance(__instance); } catch { isP2 = false; }
				if (!isP2)
				{
					try
					{
						PlayerController p2 = null;
						try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
						if (!ReferenceEquals(p2, null) && ReferenceEquals(__instance, p2)) isP2 = true;
					}
					catch { }
				}
				if (isP2)
				{
					try
					{
						PlayerController p1 = PlayerRegistry.P1;
						if ((object)p1 != null && !ReferenceEquals(p1, __instance)) { __result = p1.HasQuestInQuestLog(questType); return false; }
					}
					catch { }
					__result = false; return false;
				}
				return true;
			}
			catch { __result = false; return false; }
		}
	}

	[HarmonyPatch(typeof(PlayerController), "HasActiveQuestType")]
	internal static class Patch_PlayerController_HasActiveQuestType_Guard
	{
		static bool Prefix(PlayerController __instance, QuestType questType, ref bool __result)
		{
			try
			{
				int idx = (int)questType;
				if (idx < 0 || idx >= 111) { __result = false; return false; }
				if ((object)__instance == null) { __result = false; return false; }
				bool isP2 = false;
				try { isP2 = P2InputGuard.IsP2Instance(__instance); } catch { isP2 = false; }
				if (!isP2)
				{
					try
					{
						PlayerController p2 = null;
						try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
						if (!ReferenceEquals(p2, null) && ReferenceEquals(__instance, p2)) isP2 = true;
					}
					catch { }
				}
				if (isP2)
				{
					try
					{
						PlayerController p1 = PlayerRegistry.P1;
						if ((object)p1 != null && !ReferenceEquals(p1, __instance)) { __result = p1.HasActiveQuestType(questType); return false; }
					}
					catch { }
					__result = false; return false;
				}
				return true;
			}
			catch { __result = false; return false; }
		}
	}

	[HarmonyPatch(typeof(Event_PlayerFishing), "SequenceStep1")]
	internal static class Patch_Event_PlayerFishing_Step1_Guard
	{
		static bool Prefix(Event_PlayerFishing __instance)
		{
			try
			{
				if ((object)P2FishingPatch.CurrentFisher == null) return true;
				Transform bob = null;
				Transform attach = null;
				try { bob = P2FishingPatch.CurrentFisher.GetFishingToolBobber(); } catch { bob = null; }
				try { attach = P2FishingPatch.CurrentFisher.GetFishingBobberAttachPoint(); } catch { attach = null; }
				if ((object)bob == null || (object)attach == null)
				{
					try { P2FishingPatch.CurrentFisher.UpdateHeldTool(); } catch {}
					try { bob = P2FishingPatch.CurrentFisher.GetFishingToolBobber(); } catch { bob = null; }
					try { attach = P2FishingPatch.CurrentFisher.GetFishingBobberAttachPoint(); } catch { attach = null; }
					if ((object)bob == null || (object)attach == null)
					{
						try { __instance.Stop(); } catch {}
						try { __instance.sequenceStep.Hold(true); } catch {}
						return false;
					}
				}
			} catch {}
			return true;
		}
	}

	[HarmonyPatch(typeof(Event_PlayerFishing), "SequenceStep2")]
	internal static class Patch_Event_PlayerFishing_Step2_Guard
	{
		static bool Prefix(Event_PlayerFishing __instance)
		{
			try
			{
				if ((object)P2FishingPatch.CurrentFisher == null) return true;
				FieldInfo fBobber = typeof(Event_PlayerFishing).GetField("bobberTransform", BindingFlags.Instance | BindingFlags.NonPublic);
				Transform bob = null;
				if (fBobber != null)
				{
					try { bob = fBobber.GetValue(__instance) as Transform; } catch { bob = null; }
				}
				if ((object)bob == null)
				{
					try { bob = P2FishingPatch.CurrentFisher.GetFishingToolBobber(); } catch { bob = null; }
				}
				if ((object)bob == null)
				{
					try { __instance.Stop(); } catch {}
					try { __instance.sequenceStep.Hold(false); } catch {}
					return false;
				}
			} catch {}
			return true;
		}
	}

	[HarmonyPatch(typeof(Q_FAST_TRAVEL_TROPICS), "RegisterFishSize")]
	internal static class Patch_QFastTravelTropics_RegisterFishSize_P2Safe
	{
		private static FieldInfo _bAchievedField = null;
		private static FieldInfo _targetField = null;
		private static bool _fieldsTried = false;
		private static void EnsureFields()
		{
			if (_fieldsTried) return;
			_fieldsTried = true;
			try { _bAchievedField = typeof(Q_FAST_TRAVEL_TROPICS).GetField("bAchievedFish", BindingFlags.Instance | BindingFlags.NonPublic); } catch { _bAchievedField = null; }
			try { _targetField = typeof(Q_FAST_TRAVEL_TROPICS).GetField("target", BindingFlags.Static | BindingFlags.NonPublic); } catch { _targetField = null; }
		}
		static bool Prefix(Q_FAST_TRAVEL_TROPICS __instance, float size)
		{
			try
			{
				bool isP2 = false;
				try { isP2 = (object)P2FishingPatch.CurrentFisher != null && P2InputGuard.IsP2Instance(P2FishingPatch.CurrentFisher); } catch { isP2 = false; }
				if (!isP2) return true;
				if ((object)__instance == null) return false;
				PlayerController p1 = null;
				try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
				if ((object)p1 == null) return false;
				try
				{
					EnsureFields();
					bool hasCompleted = false;
					bool hasQuest = false;
					try { hasCompleted = p1.HasCompletedQuest(__instance.Type); } catch { hasCompleted = false; }
					try { hasQuest = p1.HasQuestInQuestLog(__instance.Type); } catch { hasQuest = false; }
					if (hasCompleted) return false;
					if (!hasQuest) return false;
					bool bAchieved = false;
					if (_bAchievedField != null)
					{
						try { object v = _bAchievedField.GetValue(__instance); if (v is bool) bAchieved = (bool)v; } catch { bAchieved = false; }
					}
					if (bAchieved) return false;
					float target = 22f;
					if (_targetField != null)
					{
						try { object tv = _targetField.GetValue(null); if (tv is float) target = (float)tv; } catch { target = 22f; }
					}
					bool achieved = size >= target;
					if (_bAchievedField != null)
					{
						try { _bAchievedField.SetValue(__instance, achieved); } catch {}
					}
					return false;
				} catch { return false; }
			}
			catch (Exception ex)
			{
				try { Debug.Log(string.Format("[YonderMultiplayerMod] RegisterFishSize P2 guard error: {0}: {1}", ex.GetType().Name, ex.Message)); } catch {}
				return false;
			}
		}
	}

	[HarmonyPatch(typeof(InputController), "PollInput_FishingMoveX")]
	internal static class Patch_InputController_PollInput_FishingMoveX_FishingP2
	{
		static bool Prefix(InputController __instance, ref float __result)
		{
			try
			{
				bool isP2 = false;
				try { isP2 = (object)P2FishingPatch.CurrentFisher != null && P2InputGuard.IsP2Instance(P2FishingPatch.CurrentFisher) && P2FishingPatch.IsFishingActive(); } catch { isP2 = false; }
				if (!isP2) return true;
				float mx = 0f;
				float my = 0f;
				try { if (Plugin.P2SourceStatic != null) mx = Plugin.P2SourceStatic.MoveX(); } catch { mx = 0f; }
				try { if (Plugin.P2SourceStatic != null) my = Plugin.P2SourceStatic.MoveY(); } catch { my = 0f; }
				float ox = mx;
				float oy = my;
				try { P2FishingPatch.RotatedP2FishingStick(mx, my, out ox, out oy); } catch { ox = mx; oy = my; }
				__result = ox;
				return false;
			} catch { return true; }
		}
	}

	[HarmonyPatch(typeof(InputController), "PollInput_FishingMoveY")]
	internal static class Patch_InputController_PollInput_FishingMoveY_FishingP2
	{
		static bool Prefix(InputController __instance, ref float __result)
		{
			try
			{
				bool isP2 = false;
				try { isP2 = (object)P2FishingPatch.CurrentFisher != null && P2InputGuard.IsP2Instance(P2FishingPatch.CurrentFisher) && P2FishingPatch.IsFishingActive(); } catch { isP2 = false; }
				if (!isP2) return true;
				float mx = 0f;
				float my = 0f;
				try { if (Plugin.P2SourceStatic != null) mx = Plugin.P2SourceStatic.MoveX(); } catch { mx = 0f; }
				try { if (Plugin.P2SourceStatic != null) my = Plugin.P2SourceStatic.MoveY(); } catch { my = 0f; }
				float ox = mx;
				float oy = my;
				try { P2FishingPatch.RotatedP2FishingStick(mx, my, out ox, out oy); } catch { ox = mx; oy = my; }
				__result = oy;
				return false;
			} catch { return true; }
		}
	}

	[HarmonyPatch(typeof(InputController), "PollInput_MenuBack")]
	internal static class Patch_InputController_PollInput_MenuBack_FishingP2
	{
		static bool Prefix(InputController __instance, ref bool __result)
		{
			try
			{
				bool isFishing = false;
				try { isFishing = P2FishingPatch.IsFishingActive(); } catch { isFishing = false; }
				if (!isFishing) return true;
				bool p1Fisher = false;
				bool p2Fisher = false;
				try { p1Fisher = P2FishingPatch.IsFisherP1(); } catch { p1Fisher = false; }
				try { p2Fisher = P2FishingPatch.IsFisherP2(); } catch { p2Fisher = false; }
				if (!p1Fisher && !p2Fisher) return true;
				bool anyBack = false;
				if (p1Fisher)
				{
					try { if (Input.GetKeyDown(KeyCode.Escape)) anyBack = true; } catch {}
					try { if (Input.GetKeyDown(KeyCode.Joystick1Button1)) anyBack = true; } catch {}
				}
				if (p2Fisher)
				{
					try { if (Input.GetKeyDown(KeyCode.Joystick2Button1)) anyBack = true; } catch {}
				}
				if (anyBack) { __result = true; return false; }
				return true;
			} catch { return true; }
		}
	}

	[HarmonyPatch(typeof(InputController), "PollInput_MenuAffirmative")]
	internal static class Patch_InputController_PollInput_MenuAffirmative_FishingP2
	{
		static bool Prefix(InputController __instance, ref bool __result)
		{
			try
			{
				bool isFishing = false;
				try { isFishing = P2FishingPatch.IsFishingActive(); } catch { isFishing = false; }
				if (!isFishing) return true;
				bool p1Fisher = false;
				bool p2Fisher = false;
				try { p1Fisher = P2FishingPatch.IsFisherP1(); } catch { p1Fisher = false; }
				try { p2Fisher = P2FishingPatch.IsFisherP2(); } catch { p2Fisher = false; }
				if (!p1Fisher && !p2Fisher) return true;
				bool any = false;
				if (p1Fisher)
				{
					try { if (Input.GetKeyDown(KeyCode.Return)) any = true; } catch {}
					try { if (Input.GetKeyDown(KeyCode.Space)) any = true; } catch {}
					try { if (Input.GetKeyDown(KeyCode.Joystick1Button0)) any = true; } catch {}
				}
				if (p2Fisher)
				{
					try { if (Input.GetKeyDown(KeyCode.Joystick2Button0)) any = true; } catch {}
					try { if (Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.JumpDown()) any = true; } catch {}
					try { if (Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.InteractDown()) any = true; } catch {}
				}
				if (any) { __result = true; return false; }
				return true;
			} catch { return true; }
		}
	}

	[HarmonyPatch(typeof(InputController), "PollInput_MenuAffirmativeAndInteract")]
	internal static class Patch_InputController_PollInput_MenuAffirmativeAndInteract_FishingP2
	{
		static bool Prefix(InputController __instance, ref bool __result)
		{
			try
			{
				bool isFishing = false;
				try { isFishing = P2FishingPatch.IsFishingActive(); } catch { isFishing = false; }
				if (!isFishing) return true;
				bool p1Fisher = false;
				bool p2Fisher = false;
				try { p1Fisher = P2FishingPatch.IsFisherP1(); } catch { p1Fisher = false; }
				try { p2Fisher = P2FishingPatch.IsFisherP2(); } catch { p2Fisher = false; }
				if (!p1Fisher && !p2Fisher) return true;
				bool any = false;
				if (p1Fisher)
				{
					try { if (Input.GetKeyDown(KeyCode.Return)) any = true; } catch {}
					try { if (Input.GetKeyDown(KeyCode.Space)) any = true; } catch {}
					try { if (Input.GetKeyDown(KeyCode.Joystick1Button0)) any = true; } catch {}
					try { if (Input.GetKeyDown(KeyCode.Joystick1Button2)) any = true; } catch {}
					try { if (Plugin.P1SourceStatic != null && Plugin.P1SourceStatic.InteractDown()) any = true; } catch {}
				}
				if (p2Fisher)
				{
					try { if (Input.GetKeyDown(KeyCode.Joystick2Button0)) any = true; } catch {}
					try { if (Input.GetKeyDown(KeyCode.Joystick2Button2)) any = true; } catch {}
					try { if (Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.JumpDown()) any = true; } catch {}
					try { if (Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.InteractDown()) any = true; } catch {}
				}
				if (any) { __result = true; return false; }
				return true;
			} catch { return true; }
		}
	}

	[HarmonyPatch(typeof(InputController), "ResolveRumbles")]
	internal static class Patch_InputController_ResolveRumbles_FishingExclusive
	{
		static void Postfix(InputController __instance)
		{
			try
			{
				bool isFishing = false;
				try { isFishing = P2FishingPatch.IsFishingActive(); } catch { isFishing = false; }
				if (!isFishing) return;
				if ((object)P2FishingPatch.CurrentFisher == null) return;
				bool isP2 = false;
				try { isP2 = P2InputGuard.IsP2Instance(P2FishingPatch.CurrentFisher); } catch { isP2 = false; }
				int targetIdx = isP2 ? 1 : 0;
				int otherIdx = isP2 ? 0 : 1;
				FieldInfo fUseRewired = null;
				try { fUseRewired = typeof(InputController).GetField("bUseRewired", BindingFlags.Instance | BindingFlags.NonPublic); } catch { fUseRewired = null; }
				bool useRewired = true;
				try { if (fUseRewired != null) useRewired = (bool)fUseRewired.GetValue(__instance); } catch { useRewired = true; }
				if (!useRewired) return;
				FieldInfo fFreq = null;
				FieldInfo fAmp = null;
				try { fFreq = typeof(InputController).GetField("rumbleGlobalFrequency", BindingFlags.Instance | BindingFlags.NonPublic); } catch { fFreq = null; }
				try { fAmp = typeof(InputController).GetField("rumbleGlobalAmplitude", BindingFlags.Instance | BindingFlags.NonPublic); } catch { fAmp = null; }
				if (fFreq == null || fAmp == null) return;
				float freq = 0f;
				float amp = 0f;
				try { freq = (float)fFreq.GetValue(__instance); } catch { freq = 0f; }
				try { amp = (float)fAmp.GetValue(__instance); } catch { amp = 0f; }
				float num = 0f;
				float num2 = 0f;
				try
				{
					num = Mathf.Clamp01(Mathf.Clamp01(freq) * amp);
					num2 = Mathf.Clamp01(Mathf.Clamp01(1f - freq) * amp);
				} catch { num = 0f; num2 = 0f; }
				object joysticks = null;
				FieldInfo fRewired = null;
				try { fRewired = typeof(InputController).GetField("rewiredInput", BindingFlags.Instance | BindingFlags.NonPublic); } catch { fRewired = null; }
				if (fRewired != null)
				{
					try
					{
						object rewired = fRewired.GetValue(__instance);
						if (rewired != null)
						{
							System.Reflection.PropertyInfo propControllers = rewired.GetType().GetProperty("controllers");
							if (propControllers != null)
							{
								object controllers = propControllers.GetValue(rewired, null);
								if (controllers != null)
								{
									System.Reflection.PropertyInfo propJoysticks = controllers.GetType().GetProperty("Joysticks");
									if (propJoysticks != null) joysticks = propJoysticks.GetValue(controllers, null);
								}
							}
						}
					} catch {}
				}
				if (joysticks == null)
				{
					try
					{
						System.Type tG = System.Type.GetType("Rewired.ReInput, Rewired_Core");
						if (tG != null)
						{
							System.Reflection.PropertyInfo propControllersG = tG.GetProperty("controllers");
							if (propControllersG != null)
							{
								object controllersG = propControllersG.GetValue(null, null);
								if (controllersG != null)
								{
									System.Reflection.PropertyInfo propJoysticksG = controllersG.GetType().GetProperty("Joysticks");
									if (propJoysticksG != null) joysticks = propJoysticksG.GetValue(controllersG, null);
								}
							}
						}
					} catch {}
				}
				if (joysticks == null)
				{
					try
					{
						System.Type t = System.Type.GetType("Rewired.ReInput, Rewired_Core");
						if (t != null)
						{
							System.Reflection.PropertyInfo propPlayers = t.GetProperty("players");
							if (propPlayers != null)
							{
								object players = propPlayers.GetValue(null, null);
								if (players != null)
								{
									System.Reflection.MethodInfo getPlayer = players.GetType().GetMethod("GetPlayer", new System.Type[] { typeof(int) });
									if (getPlayer != null)
									{
										object player = getPlayer.Invoke(players, new object[] { 0 });
										if (player != null)
										{
											System.Reflection.PropertyInfo propControllers2 = player.GetType().GetProperty("controllers");
											if (propControllers2 != null)
											{
												object controllers2 = propControllers2.GetValue(player, null);
												if (controllers2 != null)
												{
													System.Reflection.PropertyInfo propJoysticks2 = controllers2.GetType().GetProperty("Joysticks");
													if (propJoysticks2 != null) joysticks = propJoysticks2.GetValue(controllers2, null);
												}
											}
										}
									}
								}
							}
						}
					} catch {}
				}
				if (joysticks == null) return;
				int count = 0;
				try
				{
					System.Reflection.PropertyInfo propCount = joysticks.GetType().GetProperty("Count");
					if (propCount != null)
					{
						object cv = propCount.GetValue(joysticks, null);
						if (cv is int) count = (int)cv;
					}
				} catch { count = 0; }
				if (count <= targetIdx) return;
				System.Reflection.MethodInfo getItem = null;
				try { getItem = joysticks.GetType().GetMethod("get_Item", new System.Type[] { typeof(int) }); } catch { getItem = null; }
				if (getItem == null) return;
				object targetJoy = null;
				object otherJoy = null;
				try { targetJoy = getItem.Invoke(joysticks, new object[] { targetIdx }); } catch { targetJoy = null; }
				try { if (count > otherIdx) otherJoy = getItem.Invoke(joysticks, new object[] { otherIdx }); } catch { otherJoy = null; }
				bool shouldVibrate = false;
				try { shouldVibrate = amp > 0.0001f && freq > 0.0001f; } catch { shouldVibrate = false; }
				if ((object)otherJoy != null)
				{
					try
					{
						System.Reflection.MethodInfo stop = otherJoy.GetType().GetMethod("StopVibration");
						if (stop != null) stop.Invoke(otherJoy, null);
					} catch {}
				}
				if ((object)targetJoy != null)
				{
					try
					{
						System.Reflection.PropertyInfo propSup = targetJoy.GetType().GetProperty("supportsVibration");
						bool sup = true;
						if (propSup != null)
						{
							object sv = propSup.GetValue(targetJoy, null);
							if (sv is bool) sup = (bool)sv;
						}
						if (sup && shouldVibrate)
						{
							System.Reflection.MethodInfo setV = targetJoy.GetType().GetMethod("SetVibration", new System.Type[] { typeof(float), typeof(float) });
							if (setV != null) setV.Invoke(targetJoy, new object[] { num, num2 });
						}
						else
						{
							System.Reflection.MethodInfo stop2 = targetJoy.GetType().GetMethod("StopVibration");
							if (stop2 != null) stop2.Invoke(targetJoy, null);
						}
					} catch {}
				}
				int extra = 2;
				if (count > extra)
				{
					for (int i = extra; i < count; i++)
					{
						try
						{
							object joy = getItem.Invoke(joysticks, new object[] { i });
							if (joy != null)
							{
								System.Reflection.MethodInfo stop3 = joy.GetType().GetMethod("StopVibration");
								if (stop3 != null) stop3.Invoke(joy, null);
							}
						} catch {}
					}
				}
			} catch {}
		}
	}

	[HarmonyPatch(typeof(PlayerController), "IsAllowedToInteract")]
	internal static class Patch_PlayerController_IsAllowedToInteract_P2Pole
	{
		static bool Prefix(PlayerController __instance, ref bool __result)
		{
			try
			{
				if ((object)__instance == null) return true;
				bool isP2 = false;
				try { isP2 = P2InputGuard.IsP2Instance(__instance); } catch { isP2 = false; }
				if (!isP2) return true;
				bool res = false;
				try { res = __instance.loco.bGrounded && !__instance.IsDrowning(); } catch { res = false; }
				__result = res;
				return false;
			} catch { return true; }
		}
	}

	[HarmonyPatch(typeof(OBJ_WaterBody), "AttemptHarvest")]
	internal static class Patch_OBJWaterBody_AttemptHarvest_Fisher
	{
		static bool Prefix(OBJ_WaterBody __instance, IngredientTypes fishType)
		{
			try
			{
				if ((object)P2FishingPatch.CurrentFisher == null) return true;
				bool isP2 = false;
				try { isP2 = P2InputGuard.IsP2Instance(P2FishingPatch.CurrentFisher); } catch { isP2 = false; }
				if (!isP2) return true;
				PlayerController p1 = null;
				try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
				if ((object)p1 == null) return true;
				try { p1.AddItem(fishType, true); } catch {}
				try { if ((object)SoundController.instance != null) SoundController.instance.Play_RandomPickupSound(); } catch {}
				try
				{
					FieldInfo fUses = typeof(OBJ_WaterBody).GetField("currentNumberOfUses", BindingFlags.Instance | BindingFlags.NonPublic);
					FieldInfo fConsumed = typeof(OBJ_WaterBody).GetField("bConsumed", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
					FieldInfo fConsumedTime = typeof(OBJ_WaterBody).GetField("consumedTime", BindingFlags.Instance | BindingFlags.NonPublic);
					if (fUses != null)
					{
						int uses = 0;
						try { uses = (int)fUses.GetValue(__instance); } catch { uses = 0; }
						uses--;
						try { fUses.SetValue(__instance, uses); } catch {}
						if (uses <= 0)
						{
							try { if (fConsumed != null) fConsumed.SetValue(__instance, true); } catch {}
							try { if (fConsumedTime != null && (object)TimeController.instance != null) fConsumedTime.SetValue(__instance, TimeController.instance.GetGameTime()); } catch {}
						}
					}
				} catch {}
				return false;
			} catch { return true; }
		}
	}

	[HarmonyPatch(typeof(CameraController), "EnableFishingCamera")]
	internal static class Patch_CameraController_EnableFishingCamera_CoopSkip
	{
		static bool Prefix(Vector3 fishingOriginPos)
		{
			try
			{
				bool fishing = false;
				try { fishing = P2FishingPatch.IsFishingActive(); } catch { fishing = false; }
				if (fishing) return false;
				bool split = false;
				try { split = PlayerRegistry.IsP2Active; } catch { split = false; }
				if (split)
				{
					return false;
				}
				return false;
			}
			catch { return false; }
		}
	}

	[HarmonyPatch(typeof(InputController), "AreControlsLocked")]
	internal static class Patch_InputController_AreControlsLocked_FishingFreeP1
	{
		static bool Prefix(ref bool __result)
		{
			try
			{
				bool fishing = false;
				try { fishing = P2FishingPatch.IsFishingActive(); } catch { fishing = false; }
				if (!fishing) return true;
				bool p1Fisher = false;
				try { p1Fisher = P2FishingPatch.IsFisherP1(); } catch { p1Fisher = false; }
				if (p1Fisher) return true;
				__result = false;
				return false;
			}
			catch { return true; }
		}
	}

	[HarmonyPatch(typeof(PlayerController), "EvaluatePlayerInput")]
	internal static class Patch_PlayerController_EvaluatePlayerInput_FishingFreeNonFisher
	{
		private static FieldInfo _lockFlagsField = null;
		private static bool _lockFlagsTried = false;
		private static object _savedFlags = null;
		private static bool _cleared = false;

		static void Prefix(PlayerController __instance)
		{
			try
			{
				_cleared = false;
				_savedFlags = null;
				if (ReferenceEquals(__instance, null)) return;
				bool fishing = false;
				try { fishing = P2FishingPatch.IsFishingActive(); } catch { fishing = false; }
				if (!fishing) return;
				bool isFisher = false;
				try { isFisher = ReferenceEquals(__instance, P2FishingPatch.CurrentFisher); } catch { isFisher = false; }
				if (isFisher) return;
				InputController ic = null;
				try { ic = InputController.instance; } catch { ic = null; }
				if (ReferenceEquals(ic, null)) return;
				if (!_lockFlagsTried)
				{
					_lockFlagsTried = true;
					try { _lockFlagsField = typeof(InputController).GetField("inputLockedFlags", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); } catch { _lockFlagsField = null; }
				}
				if (ReferenceEquals(_lockFlagsField, null)) return;
				bool locked = false;
				try { locked = ic.AreControlsLocked(); } catch { locked = false; }
				if (!locked) return;
				try
				{
					_savedFlags = _lockFlagsField.GetValue(ic);
					_lockFlagsField.SetValue(ic, InputController.InputLockedFlags.None);
					_cleared = true;
				}
				catch { _cleared = false; _savedFlags = null; }
			}
			catch { }
		}

		static void Postfix()
		{
			try
			{
				if (!_cleared) return;
				_cleared = false;
				InputController ic = null;
				try { ic = InputController.instance; } catch { ic = null; }
				if (ReferenceEquals(ic, null)) return;
				if (ReferenceEquals(_lockFlagsField, null)) return;
				if (ReferenceEquals(_savedFlags, null)) return;
				try { _lockFlagsField.SetValue(ic, _savedFlags); } catch { }
				_savedFlags = null;
			}
			catch { }
		}
	}

	[HarmonyPatch(typeof(CoopPlayer), "ShouldPauseDrive")]
	internal static class Patch_CoopPlayer_ShouldPauseDrive_FishingFisher
	{
		static bool Prefix(ref bool __result)
		{
			try
			{
				bool fishing = false;
				try { fishing = P2FishingPatch.IsFishingActive(); } catch { fishing = false; }
				if (!fishing) return true;
				bool p2Fisher = false;
				try { p2Fisher = P2FishingPatch.IsFisherP2(); } catch { p2Fisher = false; }
				if (p2Fisher)
				{
					__result = true;
					return false;
				}
				return true;
			}
			catch { return true; }
		}
	}

	[HarmonyPatch(typeof(PlayerController), "Tick")]
	internal static class Patch_PlayerController_Tick_FishingFreeNonFisher
	{
		static void Postfix(PlayerController __instance)
		{
			try
			{
				if (ReferenceEquals(__instance, null)) return;
				bool fishing = false;
				try { fishing = P2FishingPatch.IsFishingActive(); } catch { fishing = false; }
				if (!fishing) return;
				if ((object)P2FishingPatch.CurrentFisher == null) return;
				bool isFisher = false;
				try { isFisher = ReferenceEquals(__instance, P2FishingPatch.CurrentFisher); } catch { isFisher = false; }
				if (isFisher) return;
				bool normal = false;
				try { if ((object)GameController.instance != null) normal = GameController.instance.IsGamePhase_Normal(); } catch { normal = false; }
				if (normal) return;
				bool paused = false;
				try { if ((object)TimeController.instance != null) paused = TimeController.instance.IsGamePaused(); } catch { paused = false; }
				if (paused) return;
				float dt = 0f;
				try { dt = TimeController.instance.GetGameTimeDelta(); } catch { dt = 0f; }
				if (dt <= 0f) return;
				try { if (!ReferenceEquals(__instance.loco, null)) __instance.loco.LocomoteUpdate(dt); } catch { }
				try { P2FishingPatch.RunAnimUpdate(__instance); } catch { }
				try { __instance.UpdateInteractionTarget(); } catch { }
			}
			catch { }
		}
	}

	[HarmonyPatch(typeof(PlayerController), "FixedTick")]
	internal static class Patch_PlayerController_FixedTick_FishingFreeNonFisher
	{
		static void Prefix(PlayerController __instance)
		{
			try
			{
				P2FishingPatch._fixedTickFreePass = false;
				if (ReferenceEquals(__instance, null)) return;
				bool fishing = false;
				try { fishing = P2FishingPatch.IsFishingActive(); } catch { fishing = false; }
				if (!fishing) return;
				if ((object)P2FishingPatch.CurrentFisher == null) return;
				bool isFisher = false;
				try { isFisher = ReferenceEquals(__instance, P2FishingPatch.CurrentFisher); } catch { isFisher = false; }
				if (isFisher) return;
				P2FishingPatch._fixedTickFreePass = true;
			}
			catch { try { P2FishingPatch._fixedTickFreePass = false; } catch { } }
		}

		static void Postfix()
		{
			try { P2FishingPatch._fixedTickFreePass = false; } catch { }
		}
	}

	[HarmonyPatch(typeof(GameController), "IsGamePhase_Normal")]
	internal static class Patch_GameController_IsGamePhase_Normal_FishingFreePass
	{
		static void Postfix(ref bool __result)
		{
			try
			{
				if (__result) return;
				bool pass = false;
				try { pass = P2FishingPatch._fixedTickFreePass; } catch { pass = false; }
				if (pass) __result = true;
			}
			catch { }
		}
	}
}

