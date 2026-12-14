#if USE_UNI_LUA
using LuaAPI = UniLua.Lua;
using RealStatePtr = UniLua.ILuaState;
using LuaCSFunction = UniLua.CSharpFunctionDelegate;
#else
using LuaAPI = XLua.LuaDLL.Lua;
using RealStatePtr = System.IntPtr;
using LuaCSFunction = XLua.LuaDLL.lua_CSFunction;
#endif

using XLua;
using System.Collections.Generic;


namespace XLua.CSObjectWrap
{
    using Utils = XLua.Utils;
    
    public class GameFrameworkLoggingLogLevelWrap
    {
		public static void __Register(RealStatePtr L)
        {
		    ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
		    Utils.BeginObjectRegister(typeof(GameFramework.Logging.LogLevel), L, translator, 0, 0, 0, 0);
			Utils.EndObjectRegister(typeof(GameFramework.Logging.LogLevel), L, translator, null, null, null, null, null);
			
			Utils.BeginClassRegister(typeof(GameFramework.Logging.LogLevel), L, null, 7, 0, 0);

            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Debug", GameFramework.Logging.LogLevel.Debug);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Info", GameFramework.Logging.LogLevel.Info);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Warning", GameFramework.Logging.LogLevel.Warning);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Error", GameFramework.Logging.LogLevel.Error);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Fatal", GameFramework.Logging.LogLevel.Fatal);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Off", GameFramework.Logging.LogLevel.Off);
            

			Utils.RegisterFunc(L, Utils.CLS_IDX, "__CastFrom", __CastFrom);
            
            Utils.EndClassRegister(typeof(GameFramework.Logging.LogLevel), L, translator);
        }
		
		[MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int __CastFrom(RealStatePtr L)
		{
			ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			LuaTypes lua_type = LuaAPI.lua_type(L, 1);
            if (lua_type == LuaTypes.LUA_TNUMBER)
            {
                translator.PushGameFrameworkLoggingLogLevel(L, (GameFramework.Logging.LogLevel)LuaAPI.xlua_tointeger(L, 1));
            }
			
            else if(lua_type == LuaTypes.LUA_TSTRING)
            {

			    if (LuaAPI.xlua_is_eq_str(L, 1, "Debug"))
                {
                    translator.PushGameFrameworkLoggingLogLevel(L, GameFramework.Logging.LogLevel.Debug);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Info"))
                {
                    translator.PushGameFrameworkLoggingLogLevel(L, GameFramework.Logging.LogLevel.Info);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Warning"))
                {
                    translator.PushGameFrameworkLoggingLogLevel(L, GameFramework.Logging.LogLevel.Warning);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Error"))
                {
                    translator.PushGameFrameworkLoggingLogLevel(L, GameFramework.Logging.LogLevel.Error);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Fatal"))
                {
                    translator.PushGameFrameworkLoggingLogLevel(L, GameFramework.Logging.LogLevel.Fatal);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Off"))
                {
                    translator.PushGameFrameworkLoggingLogLevel(L, GameFramework.Logging.LogLevel.Off);
                }
				else
                {
                    return LuaAPI.luaL_error(L, "invalid string for GameFramework.Logging.LogLevel!");
                }

            }
			
            else
            {
                return LuaAPI.luaL_error(L, "invalid lua type for GameFramework.Logging.LogLevel! Expect number or string, got + " + lua_type);
            }

            return 1;
		}
	}
    
    public class GameFrameworkTimerTimerTypeWrap
    {
		public static void __Register(RealStatePtr L)
        {
		    ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
		    Utils.BeginObjectRegister(typeof(GameFramework.Timer.TimerType), L, translator, 0, 0, 0, 0);
			Utils.EndObjectRegister(typeof(GameFramework.Timer.TimerType), L, translator, null, null, null, null, null);
			
			Utils.BeginClassRegister(typeof(GameFramework.Timer.TimerType), L, null, 4, 0, 0);

            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Second", GameFramework.Timer.TimerType.Second);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Minute", GameFramework.Timer.TimerType.Minute);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Hour", GameFramework.Timer.TimerType.Hour);
            

			Utils.RegisterFunc(L, Utils.CLS_IDX, "__CastFrom", __CastFrom);
            
            Utils.EndClassRegister(typeof(GameFramework.Timer.TimerType), L, translator);
        }
		
		[MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int __CastFrom(RealStatePtr L)
		{
			ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			LuaTypes lua_type = LuaAPI.lua_type(L, 1);
            if (lua_type == LuaTypes.LUA_TNUMBER)
            {
                translator.PushGameFrameworkTimerTimerType(L, (GameFramework.Timer.TimerType)LuaAPI.xlua_tointeger(L, 1));
            }
			
            else if(lua_type == LuaTypes.LUA_TSTRING)
            {

			    if (LuaAPI.xlua_is_eq_str(L, 1, "Second"))
                {
                    translator.PushGameFrameworkTimerTimerType(L, GameFramework.Timer.TimerType.Second);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Minute"))
                {
                    translator.PushGameFrameworkTimerTimerType(L, GameFramework.Timer.TimerType.Minute);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Hour"))
                {
                    translator.PushGameFrameworkTimerTimerType(L, GameFramework.Timer.TimerType.Hour);
                }
				else
                {
                    return LuaAPI.luaL_error(L, "invalid string for GameFramework.Timer.TimerType!");
                }

            }
			
            else
            {
                return LuaAPI.luaL_error(L, "invalid lua type for GameFramework.Timer.TimerType! Expect number or string, got + " + lua_type);
            }

            return 1;
		}
	}
    
    public class GameFrameworkTimeTimeBoundaryKindWrap
    {
		public static void __Register(RealStatePtr L)
        {
		    ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
		    Utils.BeginObjectRegister(typeof(GameFramework.Time.TimeBoundaryKind), L, translator, 0, 0, 0, 0);
			Utils.EndObjectRegister(typeof(GameFramework.Time.TimeBoundaryKind), L, translator, null, null, null, null, null);
			
			Utils.BeginClassRegister(typeof(GameFramework.Time.TimeBoundaryKind), L, null, 6, 0, 0);

            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "None", GameFramework.Time.TimeBoundaryKind.None);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Minute", GameFramework.Time.TimeBoundaryKind.Minute);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Hour", GameFramework.Time.TimeBoundaryKind.Hour);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Day", GameFramework.Time.TimeBoundaryKind.Day);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "All", GameFramework.Time.TimeBoundaryKind.All);
            

			Utils.RegisterFunc(L, Utils.CLS_IDX, "__CastFrom", __CastFrom);
            
            Utils.EndClassRegister(typeof(GameFramework.Time.TimeBoundaryKind), L, translator);
        }
		
		[MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int __CastFrom(RealStatePtr L)
		{
			ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			LuaTypes lua_type = LuaAPI.lua_type(L, 1);
            if (lua_type == LuaTypes.LUA_TNUMBER)
            {
                translator.PushGameFrameworkTimeTimeBoundaryKind(L, (GameFramework.Time.TimeBoundaryKind)LuaAPI.xlua_tointeger(L, 1));
            }
			
            else if(lua_type == LuaTypes.LUA_TSTRING)
            {

			    if (LuaAPI.xlua_is_eq_str(L, 1, "None"))
                {
                    translator.PushGameFrameworkTimeTimeBoundaryKind(L, GameFramework.Time.TimeBoundaryKind.None);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Minute"))
                {
                    translator.PushGameFrameworkTimeTimeBoundaryKind(L, GameFramework.Time.TimeBoundaryKind.Minute);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Hour"))
                {
                    translator.PushGameFrameworkTimeTimeBoundaryKind(L, GameFramework.Time.TimeBoundaryKind.Hour);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Day"))
                {
                    translator.PushGameFrameworkTimeTimeBoundaryKind(L, GameFramework.Time.TimeBoundaryKind.Day);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "All"))
                {
                    translator.PushGameFrameworkTimeTimeBoundaryKind(L, GameFramework.Time.TimeBoundaryKind.All);
                }
				else
                {
                    return LuaAPI.luaL_error(L, "invalid string for GameFramework.Time.TimeBoundaryKind!");
                }

            }
			
            else
            {
                return LuaAPI.luaL_error(L, "invalid lua type for GameFramework.Time.TimeBoundaryKind! Expect number or string, got + " + lua_type);
            }

            return 1;
		}
	}
    
    public class GameFrameworkUnityAudioAudioChannelWrap
    {
		public static void __Register(RealStatePtr L)
        {
		    ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
		    Utils.BeginObjectRegister(typeof(GameFramework.Unity.Audio.AudioChannel), L, translator, 0, 0, 0, 0);
			Utils.EndObjectRegister(typeof(GameFramework.Unity.Audio.AudioChannel), L, translator, null, null, null, null, null);
			
			Utils.BeginClassRegister(typeof(GameFramework.Unity.Audio.AudioChannel), L, null, 5, 0, 0);

            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Music", GameFramework.Unity.Audio.AudioChannel.Music);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Effect", GameFramework.Unity.Audio.AudioChannel.Effect);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Voice", GameFramework.Unity.Audio.AudioChannel.Voice);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "UI", GameFramework.Unity.Audio.AudioChannel.UI);
            

			Utils.RegisterFunc(L, Utils.CLS_IDX, "__CastFrom", __CastFrom);
            
            Utils.EndClassRegister(typeof(GameFramework.Unity.Audio.AudioChannel), L, translator);
        }
		
		[MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int __CastFrom(RealStatePtr L)
		{
			ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			LuaTypes lua_type = LuaAPI.lua_type(L, 1);
            if (lua_type == LuaTypes.LUA_TNUMBER)
            {
                translator.PushGameFrameworkUnityAudioAudioChannel(L, (GameFramework.Unity.Audio.AudioChannel)LuaAPI.xlua_tointeger(L, 1));
            }
			
            else if(lua_type == LuaTypes.LUA_TSTRING)
            {

			    if (LuaAPI.xlua_is_eq_str(L, 1, "Music"))
                {
                    translator.PushGameFrameworkUnityAudioAudioChannel(L, GameFramework.Unity.Audio.AudioChannel.Music);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Effect"))
                {
                    translator.PushGameFrameworkUnityAudioAudioChannel(L, GameFramework.Unity.Audio.AudioChannel.Effect);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Voice"))
                {
                    translator.PushGameFrameworkUnityAudioAudioChannel(L, GameFramework.Unity.Audio.AudioChannel.Voice);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "UI"))
                {
                    translator.PushGameFrameworkUnityAudioAudioChannel(L, GameFramework.Unity.Audio.AudioChannel.UI);
                }
				else
                {
                    return LuaAPI.luaL_error(L, "invalid string for GameFramework.Unity.Audio.AudioChannel!");
                }

            }
			
            else
            {
                return LuaAPI.luaL_error(L, "invalid lua type for GameFramework.Unity.Audio.AudioChannel! Expect number or string, got + " + lua_type);
            }

            return 1;
		}
	}
    
    public class GameFrameworkUnityAudioAudioRolloffWrap
    {
		public static void __Register(RealStatePtr L)
        {
		    ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
		    Utils.BeginObjectRegister(typeof(GameFramework.Unity.Audio.AudioRolloff), L, translator, 0, 0, 0, 0);
			Utils.EndObjectRegister(typeof(GameFramework.Unity.Audio.AudioRolloff), L, translator, null, null, null, null, null);
			
			Utils.BeginClassRegister(typeof(GameFramework.Unity.Audio.AudioRolloff), L, null, 3, 0, 0);

            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Logarithmic", GameFramework.Unity.Audio.AudioRolloff.Logarithmic);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Linear", GameFramework.Unity.Audio.AudioRolloff.Linear);
            

			Utils.RegisterFunc(L, Utils.CLS_IDX, "__CastFrom", __CastFrom);
            
            Utils.EndClassRegister(typeof(GameFramework.Unity.Audio.AudioRolloff), L, translator);
        }
		
		[MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int __CastFrom(RealStatePtr L)
		{
			ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			LuaTypes lua_type = LuaAPI.lua_type(L, 1);
            if (lua_type == LuaTypes.LUA_TNUMBER)
            {
                translator.PushGameFrameworkUnityAudioAudioRolloff(L, (GameFramework.Unity.Audio.AudioRolloff)LuaAPI.xlua_tointeger(L, 1));
            }
			
            else if(lua_type == LuaTypes.LUA_TSTRING)
            {

			    if (LuaAPI.xlua_is_eq_str(L, 1, "Logarithmic"))
                {
                    translator.PushGameFrameworkUnityAudioAudioRolloff(L, GameFramework.Unity.Audio.AudioRolloff.Logarithmic);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Linear"))
                {
                    translator.PushGameFrameworkUnityAudioAudioRolloff(L, GameFramework.Unity.Audio.AudioRolloff.Linear);
                }
				else
                {
                    return LuaAPI.luaL_error(L, "invalid string for GameFramework.Unity.Audio.AudioRolloff!");
                }

            }
			
            else
            {
                return LuaAPI.luaL_error(L, "invalid lua type for GameFramework.Unity.Audio.AudioRolloff! Expect number or string, got + " + lua_type);
            }

            return 1;
		}
	}
    
    public class GameFrameworkUnityUIUILayerWrap
    {
		public static void __Register(RealStatePtr L)
        {
		    ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
		    Utils.BeginObjectRegister(typeof(GameFramework.Unity.UI.UILayer), L, translator, 0, 0, 0, 0);
			Utils.EndObjectRegister(typeof(GameFramework.Unity.UI.UILayer), L, translator, null, null, null, null, null);
			
			Utils.BeginClassRegister(typeof(GameFramework.Unity.UI.UILayer), L, null, 9, 0, 0);

            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "None", GameFramework.Unity.UI.UILayer.None);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Background", GameFramework.Unity.UI.UILayer.Background);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Normal", GameFramework.Unity.UI.UILayer.Normal);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Window", GameFramework.Unity.UI.UILayer.Window);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Popup", GameFramework.Unity.UI.UILayer.Popup);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Tips", GameFramework.Unity.UI.UILayer.Tips);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Guide", GameFramework.Unity.UI.UILayer.Guide);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Top", GameFramework.Unity.UI.UILayer.Top);
            

			Utils.RegisterFunc(L, Utils.CLS_IDX, "__CastFrom", __CastFrom);
            
            Utils.EndClassRegister(typeof(GameFramework.Unity.UI.UILayer), L, translator);
        }
		
		[MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int __CastFrom(RealStatePtr L)
		{
			ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			LuaTypes lua_type = LuaAPI.lua_type(L, 1);
            if (lua_type == LuaTypes.LUA_TNUMBER)
            {
                translator.PushGameFrameworkUnityUIUILayer(L, (GameFramework.Unity.UI.UILayer)LuaAPI.xlua_tointeger(L, 1));
            }
			
            else if(lua_type == LuaTypes.LUA_TSTRING)
            {

			    if (LuaAPI.xlua_is_eq_str(L, 1, "None"))
                {
                    translator.PushGameFrameworkUnityUIUILayer(L, GameFramework.Unity.UI.UILayer.None);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Background"))
                {
                    translator.PushGameFrameworkUnityUIUILayer(L, GameFramework.Unity.UI.UILayer.Background);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Normal"))
                {
                    translator.PushGameFrameworkUnityUIUILayer(L, GameFramework.Unity.UI.UILayer.Normal);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Window"))
                {
                    translator.PushGameFrameworkUnityUIUILayer(L, GameFramework.Unity.UI.UILayer.Window);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Popup"))
                {
                    translator.PushGameFrameworkUnityUIUILayer(L, GameFramework.Unity.UI.UILayer.Popup);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Tips"))
                {
                    translator.PushGameFrameworkUnityUIUILayer(L, GameFramework.Unity.UI.UILayer.Tips);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Guide"))
                {
                    translator.PushGameFrameworkUnityUIUILayer(L, GameFramework.Unity.UI.UILayer.Guide);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Top"))
                {
                    translator.PushGameFrameworkUnityUIUILayer(L, GameFramework.Unity.UI.UILayer.Top);
                }
				else
                {
                    return LuaAPI.luaL_error(L, "invalid string for GameFramework.Unity.UI.UILayer!");
                }

            }
			
            else
            {
                return LuaAPI.luaL_error(L, "invalid lua type for GameFramework.Unity.UI.UILayer! Expect number or string, got + " + lua_type);
            }

            return 1;
		}
	}
    
    public class GameFrameworkUnitySceneSceneTransitionResultWrap
    {
		public static void __Register(RealStatePtr L)
        {
		    ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
		    Utils.BeginObjectRegister(typeof(GameFramework.Unity.Scene.SceneTransitionResult), L, translator, 0, 0, 0, 0);
			Utils.EndObjectRegister(typeof(GameFramework.Unity.Scene.SceneTransitionResult), L, translator, null, null, null, null, null);
			
			Utils.BeginClassRegister(typeof(GameFramework.Unity.Scene.SceneTransitionResult), L, null, 8, 0, 0);

            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Started", GameFramework.Unity.Scene.SceneTransitionResult.Started);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "AlreadyCurrent", GameFramework.Unity.Scene.SceneTransitionResult.AlreadyCurrent);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "NotFound", GameFramework.Unity.Scene.SceneTransitionResult.NotFound);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Rejected", GameFramework.Unity.Scene.SceneTransitionResult.Rejected);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Queued", GameFramework.Unity.Scene.SceneTransitionResult.Queued);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Unavailable", GameFramework.Unity.Scene.SceneTransitionResult.Unavailable);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Invalid", GameFramework.Unity.Scene.SceneTransitionResult.Invalid);
            

			Utils.RegisterFunc(L, Utils.CLS_IDX, "__CastFrom", __CastFrom);
            
            Utils.EndClassRegister(typeof(GameFramework.Unity.Scene.SceneTransitionResult), L, translator);
        }
		
		[MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int __CastFrom(RealStatePtr L)
		{
			ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			LuaTypes lua_type = LuaAPI.lua_type(L, 1);
            if (lua_type == LuaTypes.LUA_TNUMBER)
            {
                translator.PushGameFrameworkUnitySceneSceneTransitionResult(L, (GameFramework.Unity.Scene.SceneTransitionResult)LuaAPI.xlua_tointeger(L, 1));
            }
			
            else if(lua_type == LuaTypes.LUA_TSTRING)
            {

			    if (LuaAPI.xlua_is_eq_str(L, 1, "Started"))
                {
                    translator.PushGameFrameworkUnitySceneSceneTransitionResult(L, GameFramework.Unity.Scene.SceneTransitionResult.Started);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "AlreadyCurrent"))
                {
                    translator.PushGameFrameworkUnitySceneSceneTransitionResult(L, GameFramework.Unity.Scene.SceneTransitionResult.AlreadyCurrent);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "NotFound"))
                {
                    translator.PushGameFrameworkUnitySceneSceneTransitionResult(L, GameFramework.Unity.Scene.SceneTransitionResult.NotFound);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Rejected"))
                {
                    translator.PushGameFrameworkUnitySceneSceneTransitionResult(L, GameFramework.Unity.Scene.SceneTransitionResult.Rejected);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Queued"))
                {
                    translator.PushGameFrameworkUnitySceneSceneTransitionResult(L, GameFramework.Unity.Scene.SceneTransitionResult.Queued);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Unavailable"))
                {
                    translator.PushGameFrameworkUnitySceneSceneTransitionResult(L, GameFramework.Unity.Scene.SceneTransitionResult.Unavailable);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Invalid"))
                {
                    translator.PushGameFrameworkUnitySceneSceneTransitionResult(L, GameFramework.Unity.Scene.SceneTransitionResult.Invalid);
                }
				else
                {
                    return LuaAPI.luaL_error(L, "invalid string for GameFramework.Unity.Scene.SceneTransitionResult!");
                }

            }
			
            else
            {
                return LuaAPI.luaL_error(L, "invalid lua type for GameFramework.Unity.Scene.SceneTransitionResult! Expect number or string, got + " + lua_type);
            }

            return 1;
		}
	}
    
    public class GameFrameworkDiagnosticsPerformancePressureWrap
    {
		public static void __Register(RealStatePtr L)
        {
		    ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
		    Utils.BeginObjectRegister(typeof(GameFramework.Diagnostics.PerformancePressure), L, translator, 0, 0, 0, 0);
			Utils.EndObjectRegister(typeof(GameFramework.Diagnostics.PerformancePressure), L, translator, null, null, null, null, null);
			
			Utils.BeginClassRegister(typeof(GameFramework.Diagnostics.PerformancePressure), L, null, 6, 0, 0);

            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Unknown", GameFramework.Diagnostics.PerformancePressure.Unknown);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Normal", GameFramework.Diagnostics.PerformancePressure.Normal);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Elevated", GameFramework.Diagnostics.PerformancePressure.Elevated);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "High", GameFramework.Diagnostics.PerformancePressure.High);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Critical", GameFramework.Diagnostics.PerformancePressure.Critical);
            

			Utils.RegisterFunc(L, Utils.CLS_IDX, "__CastFrom", __CastFrom);
            
            Utils.EndClassRegister(typeof(GameFramework.Diagnostics.PerformancePressure), L, translator);
        }
		
		[MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int __CastFrom(RealStatePtr L)
		{
			ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			LuaTypes lua_type = LuaAPI.lua_type(L, 1);
            if (lua_type == LuaTypes.LUA_TNUMBER)
            {
                translator.PushGameFrameworkDiagnosticsPerformancePressure(L, (GameFramework.Diagnostics.PerformancePressure)LuaAPI.xlua_tointeger(L, 1));
            }
			
            else if(lua_type == LuaTypes.LUA_TSTRING)
            {

			    if (LuaAPI.xlua_is_eq_str(L, 1, "Unknown"))
                {
                    translator.PushGameFrameworkDiagnosticsPerformancePressure(L, GameFramework.Diagnostics.PerformancePressure.Unknown);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Normal"))
                {
                    translator.PushGameFrameworkDiagnosticsPerformancePressure(L, GameFramework.Diagnostics.PerformancePressure.Normal);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Elevated"))
                {
                    translator.PushGameFrameworkDiagnosticsPerformancePressure(L, GameFramework.Diagnostics.PerformancePressure.Elevated);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "High"))
                {
                    translator.PushGameFrameworkDiagnosticsPerformancePressure(L, GameFramework.Diagnostics.PerformancePressure.High);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Critical"))
                {
                    translator.PushGameFrameworkDiagnosticsPerformancePressure(L, GameFramework.Diagnostics.PerformancePressure.Critical);
                }
				else
                {
                    return LuaAPI.luaL_error(L, "invalid string for GameFramework.Diagnostics.PerformancePressure!");
                }

            }
			
            else
            {
                return LuaAPI.luaL_error(L, "invalid lua type for GameFramework.Diagnostics.PerformancePressure! Expect number or string, got + " + lua_type);
            }

            return 1;
		}
	}
    
    public class GameFrameworkSaveSaveLoadStatusWrap
    {
		public static void __Register(RealStatePtr L)
        {
		    ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
		    Utils.BeginObjectRegister(typeof(GameFramework.Save.SaveLoadStatus), L, translator, 0, 0, 0, 0);
			Utils.EndObjectRegister(typeof(GameFramework.Save.SaveLoadStatus), L, translator, null, null, null, null, null);
			
			Utils.BeginClassRegister(typeof(GameFramework.Save.SaveLoadStatus), L, null, 9, 0, 0);

            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Ok", GameFramework.Save.SaveLoadStatus.Ok);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "NotFound", GameFramework.Save.SaveLoadStatus.NotFound);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Corrupted", GameFramework.Save.SaveLoadStatus.Corrupted);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "IoError", GameFramework.Save.SaveLoadStatus.IoError);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "TooLarge", GameFramework.Save.SaveLoadStatus.TooLarge);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "InvalidSlot", GameFramework.Save.SaveLoadStatus.InvalidSlot);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "UnsupportedVersion", GameFramework.Save.SaveLoadStatus.UnsupportedVersion);
            
            Utils.RegisterObject(L, translator, Utils.CLS_IDX, "Unavailable", GameFramework.Save.SaveLoadStatus.Unavailable);
            

			Utils.RegisterFunc(L, Utils.CLS_IDX, "__CastFrom", __CastFrom);
            
            Utils.EndClassRegister(typeof(GameFramework.Save.SaveLoadStatus), L, translator);
        }
		
		[MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int __CastFrom(RealStatePtr L)
		{
			ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			LuaTypes lua_type = LuaAPI.lua_type(L, 1);
            if (lua_type == LuaTypes.LUA_TNUMBER)
            {
                translator.PushGameFrameworkSaveSaveLoadStatus(L, (GameFramework.Save.SaveLoadStatus)LuaAPI.xlua_tointeger(L, 1));
            }
			
            else if(lua_type == LuaTypes.LUA_TSTRING)
            {

			    if (LuaAPI.xlua_is_eq_str(L, 1, "Ok"))
                {
                    translator.PushGameFrameworkSaveSaveLoadStatus(L, GameFramework.Save.SaveLoadStatus.Ok);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "NotFound"))
                {
                    translator.PushGameFrameworkSaveSaveLoadStatus(L, GameFramework.Save.SaveLoadStatus.NotFound);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Corrupted"))
                {
                    translator.PushGameFrameworkSaveSaveLoadStatus(L, GameFramework.Save.SaveLoadStatus.Corrupted);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "IoError"))
                {
                    translator.PushGameFrameworkSaveSaveLoadStatus(L, GameFramework.Save.SaveLoadStatus.IoError);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "TooLarge"))
                {
                    translator.PushGameFrameworkSaveSaveLoadStatus(L, GameFramework.Save.SaveLoadStatus.TooLarge);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "InvalidSlot"))
                {
                    translator.PushGameFrameworkSaveSaveLoadStatus(L, GameFramework.Save.SaveLoadStatus.InvalidSlot);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "UnsupportedVersion"))
                {
                    translator.PushGameFrameworkSaveSaveLoadStatus(L, GameFramework.Save.SaveLoadStatus.UnsupportedVersion);
                }
				else if (LuaAPI.xlua_is_eq_str(L, 1, "Unavailable"))
                {
                    translator.PushGameFrameworkSaveSaveLoadStatus(L, GameFramework.Save.SaveLoadStatus.Unavailable);
                }
				else
                {
                    return LuaAPI.luaL_error(L, "invalid string for GameFramework.Save.SaveLoadStatus!");
                }

            }
			
            else
            {
                return LuaAPI.luaL_error(L, "invalid lua type for GameFramework.Save.SaveLoadStatus! Expect number or string, got + " + lua_type);
            }

            return 1;
		}
	}
    
}