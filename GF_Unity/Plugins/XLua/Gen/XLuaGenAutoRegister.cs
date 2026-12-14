#if USE_UNI_LUA
using LuaAPI = UniLua.Lua;
using RealStatePtr = UniLua.ILuaState;
using LuaCSFunction = UniLua.CSharpFunctionDelegate;
#else
using LuaAPI = XLua.LuaDLL.Lua;
using RealStatePtr = System.IntPtr;
using LuaCSFunction = XLua.LuaDLL.lua_CSFunction;
#endif

using System;
using System.Collections.Generic;
using System.Reflection;


namespace XLua.CSObjectWrap
{
    public class XLua_Gen_Initer_Register__
	{
        
        
        static void wrapInit0(LuaEnv luaenv, ObjectTranslator translator)
        {
        
            translator.DelayWrapLoader(typeof(GameFramework.Runtime.Time.TimeService), GameFrameworkRuntimeTimeTimeServiceWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Runtime.Diagnostics.DiagnosticsService), GameFrameworkRuntimeDiagnosticsDiagnosticsServiceWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Runtime.Pool.PoolService), GameFrameworkRuntimePoolPoolServiceWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Runtime.Async.AsyncService), GameFrameworkRuntimeAsyncAsyncServiceWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Runtime.Event.EventService), GameFrameworkRuntimeEventEventServiceWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Runtime.Tag.TagService), GameFrameworkRuntimeTagTagServiceWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Runtime.Net.NetService), GameFrameworkRuntimeNetNetServiceWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Runtime.Net.RpcService), GameFrameworkRuntimeNetRpcServiceWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Unity.Resource.ResourceService), GameFrameworkUnityResourceResourceServiceWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Unity.Scene.SceneService), GameFrameworkUnitySceneSceneServiceWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Unity.Scene.SceneFlowService), GameFrameworkUnitySceneSceneFlowServiceWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Unity.Audio.AudioService), GameFrameworkUnityAudioAudioServiceWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Unity.UI.UIService), GameFrameworkUnityUIUIServiceWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Unity.Coroutine.CoroutineService), GameFrameworkUnityCoroutineCoroutineServiceWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Unity.Lua.LuaBehaviour), GameFrameworkUnityLuaLuaBehaviourWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(UnityEngine.AnimationCurve), UnityEngineAnimationCurveWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(UnityEngine.Keyframe), UnityEngineKeyframeWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Logging.Log), GameFrameworkLoggingLogWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Logging.LogChannel), GameFrameworkLoggingLogChannelWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaTime), GameFrameworkXLuaLuaTimeWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaTimer), GameFrameworkXLuaLuaTimerWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaTimeSubscription), GameFrameworkXLuaLuaTimeSubscriptionWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaAsync), GameFrameworkXLuaLuaAsyncWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaAsyncCall), GameFrameworkXLuaLuaAsyncCallWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaAsyncGroup), GameFrameworkXLuaLuaAsyncGroupWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaEvent), GameFrameworkXLuaLuaEventWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaEventSubscription), GameFrameworkXLuaLuaEventSubscriptionWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaEventHandle), GameFrameworkXLuaLuaEventHandleWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaTag), GameFrameworkXLuaLuaTagWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaNet), GameFrameworkXLuaLuaNetWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaNetChannel), GameFrameworkXLuaLuaNetChannelWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaNetHandler), GameFrameworkXLuaLuaNetHandlerWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaNetListener), GameFrameworkXLuaLuaNetListenerWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaRpc), GameFrameworkXLuaLuaRpcWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaRpcClient), GameFrameworkXLuaLuaRpcClientWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaRpcHandler), GameFrameworkXLuaLuaRpcHandlerWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaRpcCall), GameFrameworkXLuaLuaRpcCallWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaRpcContext), GameFrameworkXLuaLuaRpcContextWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaResource), GameFrameworkXLuaLuaResourceWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaScene), GameFrameworkXLuaLuaSceneWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaSceneFlow), GameFrameworkXLuaLuaSceneFlowWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaUI), GameFrameworkXLuaLuaUIWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaAudio), GameFrameworkXLuaLuaAudioWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Unity.Audio.AudioHandle), GameFrameworkUnityAudioAudioHandleWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Unity.Audio.AudioMusicGroup), GameFrameworkUnityAudioAudioMusicGroupWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Unity.Audio.AudioSpatialSettings), GameFrameworkUnityAudioAudioSpatialSettingsWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaCoroutine), GameFrameworkXLuaLuaCoroutineWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaDiagnostics), GameFrameworkXLuaLuaDiagnosticsWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaPerformanceStats), GameFrameworkXLuaLuaPerformanceStatsWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaPool), GameFrameworkXLuaLuaPoolWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaSave), GameFrameworkXLuaLuaSaveWrap.__Register);
        
        }
        
        static void wrapInit1(LuaEnv luaenv, ObjectTranslator translator)
        {
        
            translator.DelayWrapLoader(typeof(GameFramework.XLua.LuaScript), GameFrameworkXLuaLuaScriptWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Logging.LogLevel), GameFrameworkLoggingLogLevelWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Timer.TimerType), GameFrameworkTimerTimerTypeWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Time.TimeBoundaryKind), GameFrameworkTimeTimeBoundaryKindWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Unity.Audio.AudioChannel), GameFrameworkUnityAudioAudioChannelWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Unity.Audio.AudioRolloff), GameFrameworkUnityAudioAudioRolloffWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Unity.UI.UILayer), GameFrameworkUnityUIUILayerWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Unity.Scene.SceneTransitionResult), GameFrameworkUnitySceneSceneTransitionResultWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Diagnostics.PerformancePressure), GameFrameworkDiagnosticsPerformancePressureWrap.__Register);
        
        
            translator.DelayWrapLoader(typeof(GameFramework.Save.SaveLoadStatus), GameFrameworkSaveSaveLoadStatusWrap.__Register);
        
        
        
        }
        
        static void Init(LuaEnv luaenv, ObjectTranslator translator)
        {
            
            wrapInit0(luaenv, translator);
            
            wrapInit1(luaenv, translator);
            
            
        }
        
	    static XLua_Gen_Initer_Register__()
        {
		    XLua.LuaEnv.AddIniter(Init);
		}
		
		
	}
	
}
namespace XLua
{
	public partial class ObjectTranslator
	{
		static XLua.CSObjectWrap.XLua_Gen_Initer_Register__ s_gen_reg_dumb_obj = new XLua.CSObjectWrap.XLua_Gen_Initer_Register__();
		static XLua.CSObjectWrap.XLua_Gen_Initer_Register__ gen_reg_dumb_obj {get{return s_gen_reg_dumb_obj;}}
	}
	
	internal partial class InternalGlobals
    {
	    
	    static InternalGlobals()
		{
		    extensionMethodMap = new Dictionary<Type, IEnumerable<MethodInfo>>()
			{
			    
			};
			
			genTryArrayGetPtr = StaticLuaCallbacks.__tryArrayGet;
            genTryArraySetPtr = StaticLuaCallbacks.__tryArraySet;
		}
	}
}
