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


namespace XLua
{
    public partial class ObjectTranslator
    {
        
        class IniterAdderUnityEngineVector2
        {
            static IniterAdderUnityEngineVector2()
            {
                LuaEnv.AddIniter(Init);
            }
			
			static void Init(LuaEnv luaenv, ObjectTranslator translator)
			{
			
				translator.RegisterPushAndGetAndUpdate<UnityEngine.Vector2>(translator.PushUnityEngineVector2, translator.Get, translator.UpdateUnityEngineVector2);
				translator.RegisterPushAndGetAndUpdate<UnityEngine.Vector3>(translator.PushUnityEngineVector3, translator.Get, translator.UpdateUnityEngineVector3);
				translator.RegisterPushAndGetAndUpdate<UnityEngine.Vector4>(translator.PushUnityEngineVector4, translator.Get, translator.UpdateUnityEngineVector4);
				translator.RegisterPushAndGetAndUpdate<UnityEngine.Color>(translator.PushUnityEngineColor, translator.Get, translator.UpdateUnityEngineColor);
				translator.RegisterPushAndGetAndUpdate<UnityEngine.Quaternion>(translator.PushUnityEngineQuaternion, translator.Get, translator.UpdateUnityEngineQuaternion);
				translator.RegisterPushAndGetAndUpdate<UnityEngine.Ray>(translator.PushUnityEngineRay, translator.Get, translator.UpdateUnityEngineRay);
				translator.RegisterPushAndGetAndUpdate<UnityEngine.Bounds>(translator.PushUnityEngineBounds, translator.Get, translator.UpdateUnityEngineBounds);
				translator.RegisterPushAndGetAndUpdate<UnityEngine.Ray2D>(translator.PushUnityEngineRay2D, translator.Get, translator.UpdateUnityEngineRay2D);
				translator.RegisterPushAndGetAndUpdate<GameFramework.Logging.LogLevel>(translator.PushGameFrameworkLoggingLogLevel, translator.Get, translator.UpdateGameFrameworkLoggingLogLevel);
				translator.RegisterPushAndGetAndUpdate<GameFramework.Timer.TimerType>(translator.PushGameFrameworkTimerTimerType, translator.Get, translator.UpdateGameFrameworkTimerTimerType);
				translator.RegisterPushAndGetAndUpdate<GameFramework.Time.TimeBoundaryKind>(translator.PushGameFrameworkTimeTimeBoundaryKind, translator.Get, translator.UpdateGameFrameworkTimeTimeBoundaryKind);
				translator.RegisterPushAndGetAndUpdate<GameFramework.Unity.Audio.AudioChannel>(translator.PushGameFrameworkUnityAudioAudioChannel, translator.Get, translator.UpdateGameFrameworkUnityAudioAudioChannel);
				translator.RegisterPushAndGetAndUpdate<GameFramework.Unity.Audio.AudioRolloff>(translator.PushGameFrameworkUnityAudioAudioRolloff, translator.Get, translator.UpdateGameFrameworkUnityAudioAudioRolloff);
				translator.RegisterPushAndGetAndUpdate<GameFramework.Unity.UI.UILayer>(translator.PushGameFrameworkUnityUIUILayer, translator.Get, translator.UpdateGameFrameworkUnityUIUILayer);
				translator.RegisterPushAndGetAndUpdate<GameFramework.Unity.Scene.SceneTransitionResult>(translator.PushGameFrameworkUnitySceneSceneTransitionResult, translator.Get, translator.UpdateGameFrameworkUnitySceneSceneTransitionResult);
				translator.RegisterPushAndGetAndUpdate<GameFramework.Diagnostics.PerformancePressure>(translator.PushGameFrameworkDiagnosticsPerformancePressure, translator.Get, translator.UpdateGameFrameworkDiagnosticsPerformancePressure);
				translator.RegisterPushAndGetAndUpdate<GameFramework.Save.SaveLoadStatus>(translator.PushGameFrameworkSaveSaveLoadStatus, translator.Get, translator.UpdateGameFrameworkSaveSaveLoadStatus);
			
			}
        }
        
        static IniterAdderUnityEngineVector2 s_IniterAdderUnityEngineVector2_dumb_obj = new IniterAdderUnityEngineVector2();
        static IniterAdderUnityEngineVector2 IniterAdderUnityEngineVector2_dumb_obj {get{return s_IniterAdderUnityEngineVector2_dumb_obj;}}
        
        
        int UnityEngineVector2_TypeID = -1;
        public void PushUnityEngineVector2(RealStatePtr L, UnityEngine.Vector2 val)
        {
            if (UnityEngineVector2_TypeID == -1)
            {
			    bool is_first;
                UnityEngineVector2_TypeID = getTypeId(L, typeof(UnityEngine.Vector2), out is_first);
				
            }
			
            IntPtr buff = LuaAPI.xlua_pushstruct(L, 8, UnityEngineVector2_TypeID);
            if (!CopyByValue.Pack(buff, 0, val))
            {
                throw new Exception("pack fail fail for UnityEngine.Vector2 ,value="+val);
            }
			
        }
		
        public void Get(RealStatePtr L, int index, out UnityEngine.Vector2 val)
        {
		    LuaTypes type = LuaAPI.lua_type(L, index);
            if (type == LuaTypes.LUA_TUSERDATA )
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != UnityEngineVector2_TypeID)
				{
				    throw new Exception("invalid userdata for UnityEngine.Vector2");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);if (!CopyByValue.UnPack(buff, 0, out val))
                {
                    throw new Exception("unpack fail for UnityEngine.Vector2");
                }
            }
			else if (type ==LuaTypes.LUA_TTABLE)
			{
			    CopyByValue.UnPack(this, L, index, out val);
			}
            else
            {
                val = (UnityEngine.Vector2)objectCasters.GetCaster(typeof(UnityEngine.Vector2))(L, index, null);
            }
        }
		
        public void UpdateUnityEngineVector2(RealStatePtr L, int index, UnityEngine.Vector2 val)
        {
		    
            if (LuaAPI.lua_type(L, index) == LuaTypes.LUA_TUSERDATA)
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != UnityEngineVector2_TypeID)
				{
				    throw new Exception("invalid userdata for UnityEngine.Vector2");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
                if (!CopyByValue.Pack(buff, 0,  val))
                {
                    throw new Exception("pack fail for UnityEngine.Vector2 ,value="+val);
                }
            }
			
            else
            {
                throw new Exception("try to update a data with lua type:" + LuaAPI.lua_type(L, index));
            }
        }
        
        int UnityEngineVector3_TypeID = -1;
        public void PushUnityEngineVector3(RealStatePtr L, UnityEngine.Vector3 val)
        {
            if (UnityEngineVector3_TypeID == -1)
            {
			    bool is_first;
                UnityEngineVector3_TypeID = getTypeId(L, typeof(UnityEngine.Vector3), out is_first);
				
            }
			
            IntPtr buff = LuaAPI.xlua_pushstruct(L, 12, UnityEngineVector3_TypeID);
            if (!CopyByValue.Pack(buff, 0, val))
            {
                throw new Exception("pack fail fail for UnityEngine.Vector3 ,value="+val);
            }
			
        }
		
        public void Get(RealStatePtr L, int index, out UnityEngine.Vector3 val)
        {
		    LuaTypes type = LuaAPI.lua_type(L, index);
            if (type == LuaTypes.LUA_TUSERDATA )
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != UnityEngineVector3_TypeID)
				{
				    throw new Exception("invalid userdata for UnityEngine.Vector3");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);if (!CopyByValue.UnPack(buff, 0, out val))
                {
                    throw new Exception("unpack fail for UnityEngine.Vector3");
                }
            }
			else if (type ==LuaTypes.LUA_TTABLE)
			{
			    CopyByValue.UnPack(this, L, index, out val);
			}
            else
            {
                val = (UnityEngine.Vector3)objectCasters.GetCaster(typeof(UnityEngine.Vector3))(L, index, null);
            }
        }
		
        public void UpdateUnityEngineVector3(RealStatePtr L, int index, UnityEngine.Vector3 val)
        {
		    
            if (LuaAPI.lua_type(L, index) == LuaTypes.LUA_TUSERDATA)
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != UnityEngineVector3_TypeID)
				{
				    throw new Exception("invalid userdata for UnityEngine.Vector3");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
                if (!CopyByValue.Pack(buff, 0,  val))
                {
                    throw new Exception("pack fail for UnityEngine.Vector3 ,value="+val);
                }
            }
			
            else
            {
                throw new Exception("try to update a data with lua type:" + LuaAPI.lua_type(L, index));
            }
        }
        
        int UnityEngineVector4_TypeID = -1;
        public void PushUnityEngineVector4(RealStatePtr L, UnityEngine.Vector4 val)
        {
            if (UnityEngineVector4_TypeID == -1)
            {
			    bool is_first;
                UnityEngineVector4_TypeID = getTypeId(L, typeof(UnityEngine.Vector4), out is_first);
				
            }
			
            IntPtr buff = LuaAPI.xlua_pushstruct(L, 16, UnityEngineVector4_TypeID);
            if (!CopyByValue.Pack(buff, 0, val))
            {
                throw new Exception("pack fail fail for UnityEngine.Vector4 ,value="+val);
            }
			
        }
		
        public void Get(RealStatePtr L, int index, out UnityEngine.Vector4 val)
        {
		    LuaTypes type = LuaAPI.lua_type(L, index);
            if (type == LuaTypes.LUA_TUSERDATA )
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != UnityEngineVector4_TypeID)
				{
				    throw new Exception("invalid userdata for UnityEngine.Vector4");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);if (!CopyByValue.UnPack(buff, 0, out val))
                {
                    throw new Exception("unpack fail for UnityEngine.Vector4");
                }
            }
			else if (type ==LuaTypes.LUA_TTABLE)
			{
			    CopyByValue.UnPack(this, L, index, out val);
			}
            else
            {
                val = (UnityEngine.Vector4)objectCasters.GetCaster(typeof(UnityEngine.Vector4))(L, index, null);
            }
        }
		
        public void UpdateUnityEngineVector4(RealStatePtr L, int index, UnityEngine.Vector4 val)
        {
		    
            if (LuaAPI.lua_type(L, index) == LuaTypes.LUA_TUSERDATA)
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != UnityEngineVector4_TypeID)
				{
				    throw new Exception("invalid userdata for UnityEngine.Vector4");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
                if (!CopyByValue.Pack(buff, 0,  val))
                {
                    throw new Exception("pack fail for UnityEngine.Vector4 ,value="+val);
                }
            }
			
            else
            {
                throw new Exception("try to update a data with lua type:" + LuaAPI.lua_type(L, index));
            }
        }
        
        int UnityEngineColor_TypeID = -1;
        public void PushUnityEngineColor(RealStatePtr L, UnityEngine.Color val)
        {
            if (UnityEngineColor_TypeID == -1)
            {
			    bool is_first;
                UnityEngineColor_TypeID = getTypeId(L, typeof(UnityEngine.Color), out is_first);
				
            }
			
            IntPtr buff = LuaAPI.xlua_pushstruct(L, 16, UnityEngineColor_TypeID);
            if (!CopyByValue.Pack(buff, 0, val))
            {
                throw new Exception("pack fail fail for UnityEngine.Color ,value="+val);
            }
			
        }
		
        public void Get(RealStatePtr L, int index, out UnityEngine.Color val)
        {
		    LuaTypes type = LuaAPI.lua_type(L, index);
            if (type == LuaTypes.LUA_TUSERDATA )
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != UnityEngineColor_TypeID)
				{
				    throw new Exception("invalid userdata for UnityEngine.Color");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);if (!CopyByValue.UnPack(buff, 0, out val))
                {
                    throw new Exception("unpack fail for UnityEngine.Color");
                }
            }
			else if (type ==LuaTypes.LUA_TTABLE)
			{
			    CopyByValue.UnPack(this, L, index, out val);
			}
            else
            {
                val = (UnityEngine.Color)objectCasters.GetCaster(typeof(UnityEngine.Color))(L, index, null);
            }
        }
		
        public void UpdateUnityEngineColor(RealStatePtr L, int index, UnityEngine.Color val)
        {
		    
            if (LuaAPI.lua_type(L, index) == LuaTypes.LUA_TUSERDATA)
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != UnityEngineColor_TypeID)
				{
				    throw new Exception("invalid userdata for UnityEngine.Color");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
                if (!CopyByValue.Pack(buff, 0,  val))
                {
                    throw new Exception("pack fail for UnityEngine.Color ,value="+val);
                }
            }
			
            else
            {
                throw new Exception("try to update a data with lua type:" + LuaAPI.lua_type(L, index));
            }
        }
        
        int UnityEngineQuaternion_TypeID = -1;
        public void PushUnityEngineQuaternion(RealStatePtr L, UnityEngine.Quaternion val)
        {
            if (UnityEngineQuaternion_TypeID == -1)
            {
			    bool is_first;
                UnityEngineQuaternion_TypeID = getTypeId(L, typeof(UnityEngine.Quaternion), out is_first);
				
            }
			
            IntPtr buff = LuaAPI.xlua_pushstruct(L, 16, UnityEngineQuaternion_TypeID);
            if (!CopyByValue.Pack(buff, 0, val))
            {
                throw new Exception("pack fail fail for UnityEngine.Quaternion ,value="+val);
            }
			
        }
		
        public void Get(RealStatePtr L, int index, out UnityEngine.Quaternion val)
        {
		    LuaTypes type = LuaAPI.lua_type(L, index);
            if (type == LuaTypes.LUA_TUSERDATA )
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != UnityEngineQuaternion_TypeID)
				{
				    throw new Exception("invalid userdata for UnityEngine.Quaternion");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);if (!CopyByValue.UnPack(buff, 0, out val))
                {
                    throw new Exception("unpack fail for UnityEngine.Quaternion");
                }
            }
			else if (type ==LuaTypes.LUA_TTABLE)
			{
			    CopyByValue.UnPack(this, L, index, out val);
			}
            else
            {
                val = (UnityEngine.Quaternion)objectCasters.GetCaster(typeof(UnityEngine.Quaternion))(L, index, null);
            }
        }
		
        public void UpdateUnityEngineQuaternion(RealStatePtr L, int index, UnityEngine.Quaternion val)
        {
		    
            if (LuaAPI.lua_type(L, index) == LuaTypes.LUA_TUSERDATA)
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != UnityEngineQuaternion_TypeID)
				{
				    throw new Exception("invalid userdata for UnityEngine.Quaternion");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
                if (!CopyByValue.Pack(buff, 0,  val))
                {
                    throw new Exception("pack fail for UnityEngine.Quaternion ,value="+val);
                }
            }
			
            else
            {
                throw new Exception("try to update a data with lua type:" + LuaAPI.lua_type(L, index));
            }
        }
        
        int UnityEngineRay_TypeID = -1;
        public void PushUnityEngineRay(RealStatePtr L, UnityEngine.Ray val)
        {
            if (UnityEngineRay_TypeID == -1)
            {
			    bool is_first;
                UnityEngineRay_TypeID = getTypeId(L, typeof(UnityEngine.Ray), out is_first);
				
            }
			
            IntPtr buff = LuaAPI.xlua_pushstruct(L, 24, UnityEngineRay_TypeID);
            if (!CopyByValue.Pack(buff, 0, val))
            {
                throw new Exception("pack fail fail for UnityEngine.Ray ,value="+val);
            }
			
        }
		
        public void Get(RealStatePtr L, int index, out UnityEngine.Ray val)
        {
		    LuaTypes type = LuaAPI.lua_type(L, index);
            if (type == LuaTypes.LUA_TUSERDATA )
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != UnityEngineRay_TypeID)
				{
				    throw new Exception("invalid userdata for UnityEngine.Ray");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);if (!CopyByValue.UnPack(buff, 0, out val))
                {
                    throw new Exception("unpack fail for UnityEngine.Ray");
                }
            }
			else if (type ==LuaTypes.LUA_TTABLE)
			{
			    CopyByValue.UnPack(this, L, index, out val);
			}
            else
            {
                val = (UnityEngine.Ray)objectCasters.GetCaster(typeof(UnityEngine.Ray))(L, index, null);
            }
        }
		
        public void UpdateUnityEngineRay(RealStatePtr L, int index, UnityEngine.Ray val)
        {
		    
            if (LuaAPI.lua_type(L, index) == LuaTypes.LUA_TUSERDATA)
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != UnityEngineRay_TypeID)
				{
				    throw new Exception("invalid userdata for UnityEngine.Ray");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
                if (!CopyByValue.Pack(buff, 0,  val))
                {
                    throw new Exception("pack fail for UnityEngine.Ray ,value="+val);
                }
            }
			
            else
            {
                throw new Exception("try to update a data with lua type:" + LuaAPI.lua_type(L, index));
            }
        }
        
        int UnityEngineBounds_TypeID = -1;
        public void PushUnityEngineBounds(RealStatePtr L, UnityEngine.Bounds val)
        {
            if (UnityEngineBounds_TypeID == -1)
            {
			    bool is_first;
                UnityEngineBounds_TypeID = getTypeId(L, typeof(UnityEngine.Bounds), out is_first);
				
            }
			
            IntPtr buff = LuaAPI.xlua_pushstruct(L, 24, UnityEngineBounds_TypeID);
            if (!CopyByValue.Pack(buff, 0, val))
            {
                throw new Exception("pack fail fail for UnityEngine.Bounds ,value="+val);
            }
			
        }
		
        public void Get(RealStatePtr L, int index, out UnityEngine.Bounds val)
        {
		    LuaTypes type = LuaAPI.lua_type(L, index);
            if (type == LuaTypes.LUA_TUSERDATA )
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != UnityEngineBounds_TypeID)
				{
				    throw new Exception("invalid userdata for UnityEngine.Bounds");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);if (!CopyByValue.UnPack(buff, 0, out val))
                {
                    throw new Exception("unpack fail for UnityEngine.Bounds");
                }
            }
			else if (type ==LuaTypes.LUA_TTABLE)
			{
			    CopyByValue.UnPack(this, L, index, out val);
			}
            else
            {
                val = (UnityEngine.Bounds)objectCasters.GetCaster(typeof(UnityEngine.Bounds))(L, index, null);
            }
        }
		
        public void UpdateUnityEngineBounds(RealStatePtr L, int index, UnityEngine.Bounds val)
        {
		    
            if (LuaAPI.lua_type(L, index) == LuaTypes.LUA_TUSERDATA)
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != UnityEngineBounds_TypeID)
				{
				    throw new Exception("invalid userdata for UnityEngine.Bounds");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
                if (!CopyByValue.Pack(buff, 0,  val))
                {
                    throw new Exception("pack fail for UnityEngine.Bounds ,value="+val);
                }
            }
			
            else
            {
                throw new Exception("try to update a data with lua type:" + LuaAPI.lua_type(L, index));
            }
        }
        
        int UnityEngineRay2D_TypeID = -1;
        public void PushUnityEngineRay2D(RealStatePtr L, UnityEngine.Ray2D val)
        {
            if (UnityEngineRay2D_TypeID == -1)
            {
			    bool is_first;
                UnityEngineRay2D_TypeID = getTypeId(L, typeof(UnityEngine.Ray2D), out is_first);
				
            }
			
            IntPtr buff = LuaAPI.xlua_pushstruct(L, 16, UnityEngineRay2D_TypeID);
            if (!CopyByValue.Pack(buff, 0, val))
            {
                throw new Exception("pack fail fail for UnityEngine.Ray2D ,value="+val);
            }
			
        }
		
        public void Get(RealStatePtr L, int index, out UnityEngine.Ray2D val)
        {
		    LuaTypes type = LuaAPI.lua_type(L, index);
            if (type == LuaTypes.LUA_TUSERDATA )
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != UnityEngineRay2D_TypeID)
				{
				    throw new Exception("invalid userdata for UnityEngine.Ray2D");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);if (!CopyByValue.UnPack(buff, 0, out val))
                {
                    throw new Exception("unpack fail for UnityEngine.Ray2D");
                }
            }
			else if (type ==LuaTypes.LUA_TTABLE)
			{
			    CopyByValue.UnPack(this, L, index, out val);
			}
            else
            {
                val = (UnityEngine.Ray2D)objectCasters.GetCaster(typeof(UnityEngine.Ray2D))(L, index, null);
            }
        }
		
        public void UpdateUnityEngineRay2D(RealStatePtr L, int index, UnityEngine.Ray2D val)
        {
		    
            if (LuaAPI.lua_type(L, index) == LuaTypes.LUA_TUSERDATA)
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != UnityEngineRay2D_TypeID)
				{
				    throw new Exception("invalid userdata for UnityEngine.Ray2D");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
                if (!CopyByValue.Pack(buff, 0,  val))
                {
                    throw new Exception("pack fail for UnityEngine.Ray2D ,value="+val);
                }
            }
			
            else
            {
                throw new Exception("try to update a data with lua type:" + LuaAPI.lua_type(L, index));
            }
        }
        
        int GameFrameworkLoggingLogLevel_TypeID = -1;
		int GameFrameworkLoggingLogLevel_EnumRef = -1;
        
        public void PushGameFrameworkLoggingLogLevel(RealStatePtr L, GameFramework.Logging.LogLevel val)
        {
            if (GameFrameworkLoggingLogLevel_TypeID == -1)
            {
			    bool is_first;
                GameFrameworkLoggingLogLevel_TypeID = getTypeId(L, typeof(GameFramework.Logging.LogLevel), out is_first);
				
				if (GameFrameworkLoggingLogLevel_EnumRef == -1)
				{
				    Utils.LoadCSTable(L, typeof(GameFramework.Logging.LogLevel));
				    GameFrameworkLoggingLogLevel_EnumRef = LuaAPI.luaL_ref(L, LuaIndexes.LUA_REGISTRYINDEX);
				}
				
            }
			
			if (LuaAPI.xlua_tryget_cachedud(L, (int)val, GameFrameworkLoggingLogLevel_EnumRef) == 1)
            {
			    return;
			}
			
            IntPtr buff = LuaAPI.xlua_pushstruct(L, 4, GameFrameworkLoggingLogLevel_TypeID);
            if (!CopyByValue.Pack(buff, 0, (int)val))
            {
                throw new Exception("pack fail fail for GameFramework.Logging.LogLevel ,value="+val);
            }
			
			LuaAPI.lua_getref(L, GameFrameworkLoggingLogLevel_EnumRef);
			LuaAPI.lua_pushvalue(L, -2);
			LuaAPI.xlua_rawseti(L, -2, (int)val);
			LuaAPI.lua_pop(L, 1);
			
        }
		
        public void Get(RealStatePtr L, int index, out GameFramework.Logging.LogLevel val)
        {
		    LuaTypes type = LuaAPI.lua_type(L, index);
            if (type == LuaTypes.LUA_TUSERDATA )
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != GameFrameworkLoggingLogLevel_TypeID)
				{
				    throw new Exception("invalid userdata for GameFramework.Logging.LogLevel");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
				int e;
                if (!CopyByValue.UnPack(buff, 0, out e))
                {
                    throw new Exception("unpack fail for GameFramework.Logging.LogLevel");
                }
				val = (GameFramework.Logging.LogLevel)e;
                
            }
            else
            {
                val = (GameFramework.Logging.LogLevel)objectCasters.GetCaster(typeof(GameFramework.Logging.LogLevel))(L, index, null);
            }
        }
		
        public void UpdateGameFrameworkLoggingLogLevel(RealStatePtr L, int index, GameFramework.Logging.LogLevel val)
        {
		    
            if (LuaAPI.lua_type(L, index) == LuaTypes.LUA_TUSERDATA)
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != GameFrameworkLoggingLogLevel_TypeID)
				{
				    throw new Exception("invalid userdata for GameFramework.Logging.LogLevel");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
                if (!CopyByValue.Pack(buff, 0,  (int)val))
                {
                    throw new Exception("pack fail for GameFramework.Logging.LogLevel ,value="+val);
                }
            }
			
            else
            {
                throw new Exception("try to update a data with lua type:" + LuaAPI.lua_type(L, index));
            }
        }
        
        int GameFrameworkTimerTimerType_TypeID = -1;
		int GameFrameworkTimerTimerType_EnumRef = -1;
        
        public void PushGameFrameworkTimerTimerType(RealStatePtr L, GameFramework.Timer.TimerType val)
        {
            if (GameFrameworkTimerTimerType_TypeID == -1)
            {
			    bool is_first;
                GameFrameworkTimerTimerType_TypeID = getTypeId(L, typeof(GameFramework.Timer.TimerType), out is_first);
				
				if (GameFrameworkTimerTimerType_EnumRef == -1)
				{
				    Utils.LoadCSTable(L, typeof(GameFramework.Timer.TimerType));
				    GameFrameworkTimerTimerType_EnumRef = LuaAPI.luaL_ref(L, LuaIndexes.LUA_REGISTRYINDEX);
				}
				
            }
			
			if (LuaAPI.xlua_tryget_cachedud(L, (int)val, GameFrameworkTimerTimerType_EnumRef) == 1)
            {
			    return;
			}
			
            IntPtr buff = LuaAPI.xlua_pushstruct(L, 4, GameFrameworkTimerTimerType_TypeID);
            if (!CopyByValue.Pack(buff, 0, (int)val))
            {
                throw new Exception("pack fail fail for GameFramework.Timer.TimerType ,value="+val);
            }
			
			LuaAPI.lua_getref(L, GameFrameworkTimerTimerType_EnumRef);
			LuaAPI.lua_pushvalue(L, -2);
			LuaAPI.xlua_rawseti(L, -2, (int)val);
			LuaAPI.lua_pop(L, 1);
			
        }
		
        public void Get(RealStatePtr L, int index, out GameFramework.Timer.TimerType val)
        {
		    LuaTypes type = LuaAPI.lua_type(L, index);
            if (type == LuaTypes.LUA_TUSERDATA )
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != GameFrameworkTimerTimerType_TypeID)
				{
				    throw new Exception("invalid userdata for GameFramework.Timer.TimerType");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
				int e;
                if (!CopyByValue.UnPack(buff, 0, out e))
                {
                    throw new Exception("unpack fail for GameFramework.Timer.TimerType");
                }
				val = (GameFramework.Timer.TimerType)e;
                
            }
            else
            {
                val = (GameFramework.Timer.TimerType)objectCasters.GetCaster(typeof(GameFramework.Timer.TimerType))(L, index, null);
            }
        }
		
        public void UpdateGameFrameworkTimerTimerType(RealStatePtr L, int index, GameFramework.Timer.TimerType val)
        {
		    
            if (LuaAPI.lua_type(L, index) == LuaTypes.LUA_TUSERDATA)
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != GameFrameworkTimerTimerType_TypeID)
				{
				    throw new Exception("invalid userdata for GameFramework.Timer.TimerType");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
                if (!CopyByValue.Pack(buff, 0,  (int)val))
                {
                    throw new Exception("pack fail for GameFramework.Timer.TimerType ,value="+val);
                }
            }
			
            else
            {
                throw new Exception("try to update a data with lua type:" + LuaAPI.lua_type(L, index));
            }
        }
        
        int GameFrameworkTimeTimeBoundaryKind_TypeID = -1;
		int GameFrameworkTimeTimeBoundaryKind_EnumRef = -1;
        
        public void PushGameFrameworkTimeTimeBoundaryKind(RealStatePtr L, GameFramework.Time.TimeBoundaryKind val)
        {
            if (GameFrameworkTimeTimeBoundaryKind_TypeID == -1)
            {
			    bool is_first;
                GameFrameworkTimeTimeBoundaryKind_TypeID = getTypeId(L, typeof(GameFramework.Time.TimeBoundaryKind), out is_first);
				
				if (GameFrameworkTimeTimeBoundaryKind_EnumRef == -1)
				{
				    Utils.LoadCSTable(L, typeof(GameFramework.Time.TimeBoundaryKind));
				    GameFrameworkTimeTimeBoundaryKind_EnumRef = LuaAPI.luaL_ref(L, LuaIndexes.LUA_REGISTRYINDEX);
				}
				
            }
			
			if (LuaAPI.xlua_tryget_cachedud(L, (int)val, GameFrameworkTimeTimeBoundaryKind_EnumRef) == 1)
            {
			    return;
			}
			
            IntPtr buff = LuaAPI.xlua_pushstruct(L, 4, GameFrameworkTimeTimeBoundaryKind_TypeID);
            if (!CopyByValue.Pack(buff, 0, (int)val))
            {
                throw new Exception("pack fail fail for GameFramework.Time.TimeBoundaryKind ,value="+val);
            }
			
			LuaAPI.lua_getref(L, GameFrameworkTimeTimeBoundaryKind_EnumRef);
			LuaAPI.lua_pushvalue(L, -2);
			LuaAPI.xlua_rawseti(L, -2, (int)val);
			LuaAPI.lua_pop(L, 1);
			
        }
		
        public void Get(RealStatePtr L, int index, out GameFramework.Time.TimeBoundaryKind val)
        {
		    LuaTypes type = LuaAPI.lua_type(L, index);
            if (type == LuaTypes.LUA_TUSERDATA )
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != GameFrameworkTimeTimeBoundaryKind_TypeID)
				{
				    throw new Exception("invalid userdata for GameFramework.Time.TimeBoundaryKind");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
				int e;
                if (!CopyByValue.UnPack(buff, 0, out e))
                {
                    throw new Exception("unpack fail for GameFramework.Time.TimeBoundaryKind");
                }
				val = (GameFramework.Time.TimeBoundaryKind)e;
                
            }
            else
            {
                val = (GameFramework.Time.TimeBoundaryKind)objectCasters.GetCaster(typeof(GameFramework.Time.TimeBoundaryKind))(L, index, null);
            }
        }
		
        public void UpdateGameFrameworkTimeTimeBoundaryKind(RealStatePtr L, int index, GameFramework.Time.TimeBoundaryKind val)
        {
		    
            if (LuaAPI.lua_type(L, index) == LuaTypes.LUA_TUSERDATA)
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != GameFrameworkTimeTimeBoundaryKind_TypeID)
				{
				    throw new Exception("invalid userdata for GameFramework.Time.TimeBoundaryKind");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
                if (!CopyByValue.Pack(buff, 0,  (int)val))
                {
                    throw new Exception("pack fail for GameFramework.Time.TimeBoundaryKind ,value="+val);
                }
            }
			
            else
            {
                throw new Exception("try to update a data with lua type:" + LuaAPI.lua_type(L, index));
            }
        }
        
        int GameFrameworkUnityAudioAudioChannel_TypeID = -1;
		int GameFrameworkUnityAudioAudioChannel_EnumRef = -1;
        
        public void PushGameFrameworkUnityAudioAudioChannel(RealStatePtr L, GameFramework.Unity.Audio.AudioChannel val)
        {
            if (GameFrameworkUnityAudioAudioChannel_TypeID == -1)
            {
			    bool is_first;
                GameFrameworkUnityAudioAudioChannel_TypeID = getTypeId(L, typeof(GameFramework.Unity.Audio.AudioChannel), out is_first);
				
				if (GameFrameworkUnityAudioAudioChannel_EnumRef == -1)
				{
				    Utils.LoadCSTable(L, typeof(GameFramework.Unity.Audio.AudioChannel));
				    GameFrameworkUnityAudioAudioChannel_EnumRef = LuaAPI.luaL_ref(L, LuaIndexes.LUA_REGISTRYINDEX);
				}
				
            }
			
			if (LuaAPI.xlua_tryget_cachedud(L, (int)val, GameFrameworkUnityAudioAudioChannel_EnumRef) == 1)
            {
			    return;
			}
			
            IntPtr buff = LuaAPI.xlua_pushstruct(L, 4, GameFrameworkUnityAudioAudioChannel_TypeID);
            if (!CopyByValue.Pack(buff, 0, (int)val))
            {
                throw new Exception("pack fail fail for GameFramework.Unity.Audio.AudioChannel ,value="+val);
            }
			
			LuaAPI.lua_getref(L, GameFrameworkUnityAudioAudioChannel_EnumRef);
			LuaAPI.lua_pushvalue(L, -2);
			LuaAPI.xlua_rawseti(L, -2, (int)val);
			LuaAPI.lua_pop(L, 1);
			
        }
		
        public void Get(RealStatePtr L, int index, out GameFramework.Unity.Audio.AudioChannel val)
        {
		    LuaTypes type = LuaAPI.lua_type(L, index);
            if (type == LuaTypes.LUA_TUSERDATA )
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != GameFrameworkUnityAudioAudioChannel_TypeID)
				{
				    throw new Exception("invalid userdata for GameFramework.Unity.Audio.AudioChannel");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
				int e;
                if (!CopyByValue.UnPack(buff, 0, out e))
                {
                    throw new Exception("unpack fail for GameFramework.Unity.Audio.AudioChannel");
                }
				val = (GameFramework.Unity.Audio.AudioChannel)e;
                
            }
            else
            {
                val = (GameFramework.Unity.Audio.AudioChannel)objectCasters.GetCaster(typeof(GameFramework.Unity.Audio.AudioChannel))(L, index, null);
            }
        }
		
        public void UpdateGameFrameworkUnityAudioAudioChannel(RealStatePtr L, int index, GameFramework.Unity.Audio.AudioChannel val)
        {
		    
            if (LuaAPI.lua_type(L, index) == LuaTypes.LUA_TUSERDATA)
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != GameFrameworkUnityAudioAudioChannel_TypeID)
				{
				    throw new Exception("invalid userdata for GameFramework.Unity.Audio.AudioChannel");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
                if (!CopyByValue.Pack(buff, 0,  (int)val))
                {
                    throw new Exception("pack fail for GameFramework.Unity.Audio.AudioChannel ,value="+val);
                }
            }
			
            else
            {
                throw new Exception("try to update a data with lua type:" + LuaAPI.lua_type(L, index));
            }
        }
        
        int GameFrameworkUnityAudioAudioRolloff_TypeID = -1;
		int GameFrameworkUnityAudioAudioRolloff_EnumRef = -1;
        
        public void PushGameFrameworkUnityAudioAudioRolloff(RealStatePtr L, GameFramework.Unity.Audio.AudioRolloff val)
        {
            if (GameFrameworkUnityAudioAudioRolloff_TypeID == -1)
            {
			    bool is_first;
                GameFrameworkUnityAudioAudioRolloff_TypeID = getTypeId(L, typeof(GameFramework.Unity.Audio.AudioRolloff), out is_first);
				
				if (GameFrameworkUnityAudioAudioRolloff_EnumRef == -1)
				{
				    Utils.LoadCSTable(L, typeof(GameFramework.Unity.Audio.AudioRolloff));
				    GameFrameworkUnityAudioAudioRolloff_EnumRef = LuaAPI.luaL_ref(L, LuaIndexes.LUA_REGISTRYINDEX);
				}
				
            }
			
			if (LuaAPI.xlua_tryget_cachedud(L, (int)val, GameFrameworkUnityAudioAudioRolloff_EnumRef) == 1)
            {
			    return;
			}
			
            IntPtr buff = LuaAPI.xlua_pushstruct(L, 4, GameFrameworkUnityAudioAudioRolloff_TypeID);
            if (!CopyByValue.Pack(buff, 0, (int)val))
            {
                throw new Exception("pack fail fail for GameFramework.Unity.Audio.AudioRolloff ,value="+val);
            }
			
			LuaAPI.lua_getref(L, GameFrameworkUnityAudioAudioRolloff_EnumRef);
			LuaAPI.lua_pushvalue(L, -2);
			LuaAPI.xlua_rawseti(L, -2, (int)val);
			LuaAPI.lua_pop(L, 1);
			
        }
		
        public void Get(RealStatePtr L, int index, out GameFramework.Unity.Audio.AudioRolloff val)
        {
		    LuaTypes type = LuaAPI.lua_type(L, index);
            if (type == LuaTypes.LUA_TUSERDATA )
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != GameFrameworkUnityAudioAudioRolloff_TypeID)
				{
				    throw new Exception("invalid userdata for GameFramework.Unity.Audio.AudioRolloff");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
				int e;
                if (!CopyByValue.UnPack(buff, 0, out e))
                {
                    throw new Exception("unpack fail for GameFramework.Unity.Audio.AudioRolloff");
                }
				val = (GameFramework.Unity.Audio.AudioRolloff)e;
                
            }
            else
            {
                val = (GameFramework.Unity.Audio.AudioRolloff)objectCasters.GetCaster(typeof(GameFramework.Unity.Audio.AudioRolloff))(L, index, null);
            }
        }
		
        public void UpdateGameFrameworkUnityAudioAudioRolloff(RealStatePtr L, int index, GameFramework.Unity.Audio.AudioRolloff val)
        {
		    
            if (LuaAPI.lua_type(L, index) == LuaTypes.LUA_TUSERDATA)
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != GameFrameworkUnityAudioAudioRolloff_TypeID)
				{
				    throw new Exception("invalid userdata for GameFramework.Unity.Audio.AudioRolloff");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
                if (!CopyByValue.Pack(buff, 0,  (int)val))
                {
                    throw new Exception("pack fail for GameFramework.Unity.Audio.AudioRolloff ,value="+val);
                }
            }
			
            else
            {
                throw new Exception("try to update a data with lua type:" + LuaAPI.lua_type(L, index));
            }
        }
        
        int GameFrameworkUnityUIUILayer_TypeID = -1;
		int GameFrameworkUnityUIUILayer_EnumRef = -1;
        
        public void PushGameFrameworkUnityUIUILayer(RealStatePtr L, GameFramework.Unity.UI.UILayer val)
        {
            if (GameFrameworkUnityUIUILayer_TypeID == -1)
            {
			    bool is_first;
                GameFrameworkUnityUIUILayer_TypeID = getTypeId(L, typeof(GameFramework.Unity.UI.UILayer), out is_first);
				
				if (GameFrameworkUnityUIUILayer_EnumRef == -1)
				{
				    Utils.LoadCSTable(L, typeof(GameFramework.Unity.UI.UILayer));
				    GameFrameworkUnityUIUILayer_EnumRef = LuaAPI.luaL_ref(L, LuaIndexes.LUA_REGISTRYINDEX);
				}
				
            }
			
			if (LuaAPI.xlua_tryget_cachedud(L, (int)val, GameFrameworkUnityUIUILayer_EnumRef) == 1)
            {
			    return;
			}
			
            IntPtr buff = LuaAPI.xlua_pushstruct(L, 4, GameFrameworkUnityUIUILayer_TypeID);
            if (!CopyByValue.Pack(buff, 0, (int)val))
            {
                throw new Exception("pack fail fail for GameFramework.Unity.UI.UILayer ,value="+val);
            }
			
			LuaAPI.lua_getref(L, GameFrameworkUnityUIUILayer_EnumRef);
			LuaAPI.lua_pushvalue(L, -2);
			LuaAPI.xlua_rawseti(L, -2, (int)val);
			LuaAPI.lua_pop(L, 1);
			
        }
		
        public void Get(RealStatePtr L, int index, out GameFramework.Unity.UI.UILayer val)
        {
		    LuaTypes type = LuaAPI.lua_type(L, index);
            if (type == LuaTypes.LUA_TUSERDATA )
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != GameFrameworkUnityUIUILayer_TypeID)
				{
				    throw new Exception("invalid userdata for GameFramework.Unity.UI.UILayer");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
				int e;
                if (!CopyByValue.UnPack(buff, 0, out e))
                {
                    throw new Exception("unpack fail for GameFramework.Unity.UI.UILayer");
                }
				val = (GameFramework.Unity.UI.UILayer)e;
                
            }
            else
            {
                val = (GameFramework.Unity.UI.UILayer)objectCasters.GetCaster(typeof(GameFramework.Unity.UI.UILayer))(L, index, null);
            }
        }
		
        public void UpdateGameFrameworkUnityUIUILayer(RealStatePtr L, int index, GameFramework.Unity.UI.UILayer val)
        {
		    
            if (LuaAPI.lua_type(L, index) == LuaTypes.LUA_TUSERDATA)
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != GameFrameworkUnityUIUILayer_TypeID)
				{
				    throw new Exception("invalid userdata for GameFramework.Unity.UI.UILayer");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
                if (!CopyByValue.Pack(buff, 0,  (int)val))
                {
                    throw new Exception("pack fail for GameFramework.Unity.UI.UILayer ,value="+val);
                }
            }
			
            else
            {
                throw new Exception("try to update a data with lua type:" + LuaAPI.lua_type(L, index));
            }
        }
        
        int GameFrameworkUnitySceneSceneTransitionResult_TypeID = -1;
		int GameFrameworkUnitySceneSceneTransitionResult_EnumRef = -1;
        
        public void PushGameFrameworkUnitySceneSceneTransitionResult(RealStatePtr L, GameFramework.Unity.Scene.SceneTransitionResult val)
        {
            if (GameFrameworkUnitySceneSceneTransitionResult_TypeID == -1)
            {
			    bool is_first;
                GameFrameworkUnitySceneSceneTransitionResult_TypeID = getTypeId(L, typeof(GameFramework.Unity.Scene.SceneTransitionResult), out is_first);
				
				if (GameFrameworkUnitySceneSceneTransitionResult_EnumRef == -1)
				{
				    Utils.LoadCSTable(L, typeof(GameFramework.Unity.Scene.SceneTransitionResult));
				    GameFrameworkUnitySceneSceneTransitionResult_EnumRef = LuaAPI.luaL_ref(L, LuaIndexes.LUA_REGISTRYINDEX);
				}
				
            }
			
			if (LuaAPI.xlua_tryget_cachedud(L, (int)val, GameFrameworkUnitySceneSceneTransitionResult_EnumRef) == 1)
            {
			    return;
			}
			
            IntPtr buff = LuaAPI.xlua_pushstruct(L, 4, GameFrameworkUnitySceneSceneTransitionResult_TypeID);
            if (!CopyByValue.Pack(buff, 0, (int)val))
            {
                throw new Exception("pack fail fail for GameFramework.Unity.Scene.SceneTransitionResult ,value="+val);
            }
			
			LuaAPI.lua_getref(L, GameFrameworkUnitySceneSceneTransitionResult_EnumRef);
			LuaAPI.lua_pushvalue(L, -2);
			LuaAPI.xlua_rawseti(L, -2, (int)val);
			LuaAPI.lua_pop(L, 1);
			
        }
		
        public void Get(RealStatePtr L, int index, out GameFramework.Unity.Scene.SceneTransitionResult val)
        {
		    LuaTypes type = LuaAPI.lua_type(L, index);
            if (type == LuaTypes.LUA_TUSERDATA )
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != GameFrameworkUnitySceneSceneTransitionResult_TypeID)
				{
				    throw new Exception("invalid userdata for GameFramework.Unity.Scene.SceneTransitionResult");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
				int e;
                if (!CopyByValue.UnPack(buff, 0, out e))
                {
                    throw new Exception("unpack fail for GameFramework.Unity.Scene.SceneTransitionResult");
                }
				val = (GameFramework.Unity.Scene.SceneTransitionResult)e;
                
            }
            else
            {
                val = (GameFramework.Unity.Scene.SceneTransitionResult)objectCasters.GetCaster(typeof(GameFramework.Unity.Scene.SceneTransitionResult))(L, index, null);
            }
        }
		
        public void UpdateGameFrameworkUnitySceneSceneTransitionResult(RealStatePtr L, int index, GameFramework.Unity.Scene.SceneTransitionResult val)
        {
		    
            if (LuaAPI.lua_type(L, index) == LuaTypes.LUA_TUSERDATA)
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != GameFrameworkUnitySceneSceneTransitionResult_TypeID)
				{
				    throw new Exception("invalid userdata for GameFramework.Unity.Scene.SceneTransitionResult");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
                if (!CopyByValue.Pack(buff, 0,  (int)val))
                {
                    throw new Exception("pack fail for GameFramework.Unity.Scene.SceneTransitionResult ,value="+val);
                }
            }
			
            else
            {
                throw new Exception("try to update a data with lua type:" + LuaAPI.lua_type(L, index));
            }
        }
        
        int GameFrameworkDiagnosticsPerformancePressure_TypeID = -1;
		int GameFrameworkDiagnosticsPerformancePressure_EnumRef = -1;
        
        public void PushGameFrameworkDiagnosticsPerformancePressure(RealStatePtr L, GameFramework.Diagnostics.PerformancePressure val)
        {
            if (GameFrameworkDiagnosticsPerformancePressure_TypeID == -1)
            {
			    bool is_first;
                GameFrameworkDiagnosticsPerformancePressure_TypeID = getTypeId(L, typeof(GameFramework.Diagnostics.PerformancePressure), out is_first);
				
				if (GameFrameworkDiagnosticsPerformancePressure_EnumRef == -1)
				{
				    Utils.LoadCSTable(L, typeof(GameFramework.Diagnostics.PerformancePressure));
				    GameFrameworkDiagnosticsPerformancePressure_EnumRef = LuaAPI.luaL_ref(L, LuaIndexes.LUA_REGISTRYINDEX);
				}
				
            }
			
			if (LuaAPI.xlua_tryget_cachedud(L, (int)val, GameFrameworkDiagnosticsPerformancePressure_EnumRef) == 1)
            {
			    return;
			}
			
            IntPtr buff = LuaAPI.xlua_pushstruct(L, 4, GameFrameworkDiagnosticsPerformancePressure_TypeID);
            if (!CopyByValue.Pack(buff, 0, (int)val))
            {
                throw new Exception("pack fail fail for GameFramework.Diagnostics.PerformancePressure ,value="+val);
            }
			
			LuaAPI.lua_getref(L, GameFrameworkDiagnosticsPerformancePressure_EnumRef);
			LuaAPI.lua_pushvalue(L, -2);
			LuaAPI.xlua_rawseti(L, -2, (int)val);
			LuaAPI.lua_pop(L, 1);
			
        }
		
        public void Get(RealStatePtr L, int index, out GameFramework.Diagnostics.PerformancePressure val)
        {
		    LuaTypes type = LuaAPI.lua_type(L, index);
            if (type == LuaTypes.LUA_TUSERDATA )
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != GameFrameworkDiagnosticsPerformancePressure_TypeID)
				{
				    throw new Exception("invalid userdata for GameFramework.Diagnostics.PerformancePressure");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
				int e;
                if (!CopyByValue.UnPack(buff, 0, out e))
                {
                    throw new Exception("unpack fail for GameFramework.Diagnostics.PerformancePressure");
                }
				val = (GameFramework.Diagnostics.PerformancePressure)e;
                
            }
            else
            {
                val = (GameFramework.Diagnostics.PerformancePressure)objectCasters.GetCaster(typeof(GameFramework.Diagnostics.PerformancePressure))(L, index, null);
            }
        }
		
        public void UpdateGameFrameworkDiagnosticsPerformancePressure(RealStatePtr L, int index, GameFramework.Diagnostics.PerformancePressure val)
        {
		    
            if (LuaAPI.lua_type(L, index) == LuaTypes.LUA_TUSERDATA)
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != GameFrameworkDiagnosticsPerformancePressure_TypeID)
				{
				    throw new Exception("invalid userdata for GameFramework.Diagnostics.PerformancePressure");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
                if (!CopyByValue.Pack(buff, 0,  (int)val))
                {
                    throw new Exception("pack fail for GameFramework.Diagnostics.PerformancePressure ,value="+val);
                }
            }
			
            else
            {
                throw new Exception("try to update a data with lua type:" + LuaAPI.lua_type(L, index));
            }
        }
        
        int GameFrameworkSaveSaveLoadStatus_TypeID = -1;
		int GameFrameworkSaveSaveLoadStatus_EnumRef = -1;
        
        public void PushGameFrameworkSaveSaveLoadStatus(RealStatePtr L, GameFramework.Save.SaveLoadStatus val)
        {
            if (GameFrameworkSaveSaveLoadStatus_TypeID == -1)
            {
			    bool is_first;
                GameFrameworkSaveSaveLoadStatus_TypeID = getTypeId(L, typeof(GameFramework.Save.SaveLoadStatus), out is_first);
				
				if (GameFrameworkSaveSaveLoadStatus_EnumRef == -1)
				{
				    Utils.LoadCSTable(L, typeof(GameFramework.Save.SaveLoadStatus));
				    GameFrameworkSaveSaveLoadStatus_EnumRef = LuaAPI.luaL_ref(L, LuaIndexes.LUA_REGISTRYINDEX);
				}
				
            }
			
			if (LuaAPI.xlua_tryget_cachedud(L, (int)val, GameFrameworkSaveSaveLoadStatus_EnumRef) == 1)
            {
			    return;
			}
			
            IntPtr buff = LuaAPI.xlua_pushstruct(L, 4, GameFrameworkSaveSaveLoadStatus_TypeID);
            if (!CopyByValue.Pack(buff, 0, (int)val))
            {
                throw new Exception("pack fail fail for GameFramework.Save.SaveLoadStatus ,value="+val);
            }
			
			LuaAPI.lua_getref(L, GameFrameworkSaveSaveLoadStatus_EnumRef);
			LuaAPI.lua_pushvalue(L, -2);
			LuaAPI.xlua_rawseti(L, -2, (int)val);
			LuaAPI.lua_pop(L, 1);
			
        }
		
        public void Get(RealStatePtr L, int index, out GameFramework.Save.SaveLoadStatus val)
        {
		    LuaTypes type = LuaAPI.lua_type(L, index);
            if (type == LuaTypes.LUA_TUSERDATA )
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != GameFrameworkSaveSaveLoadStatus_TypeID)
				{
				    throw new Exception("invalid userdata for GameFramework.Save.SaveLoadStatus");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
				int e;
                if (!CopyByValue.UnPack(buff, 0, out e))
                {
                    throw new Exception("unpack fail for GameFramework.Save.SaveLoadStatus");
                }
				val = (GameFramework.Save.SaveLoadStatus)e;
                
            }
            else
            {
                val = (GameFramework.Save.SaveLoadStatus)objectCasters.GetCaster(typeof(GameFramework.Save.SaveLoadStatus))(L, index, null);
            }
        }
		
        public void UpdateGameFrameworkSaveSaveLoadStatus(RealStatePtr L, int index, GameFramework.Save.SaveLoadStatus val)
        {
		    
            if (LuaAPI.lua_type(L, index) == LuaTypes.LUA_TUSERDATA)
            {
			    if (LuaAPI.xlua_gettypeid(L, index) != GameFrameworkSaveSaveLoadStatus_TypeID)
				{
				    throw new Exception("invalid userdata for GameFramework.Save.SaveLoadStatus");
				}
				
                IntPtr buff = LuaAPI.lua_touserdata(L, index);
                if (!CopyByValue.Pack(buff, 0,  (int)val))
                {
                    throw new Exception("pack fail for GameFramework.Save.SaveLoadStatus ,value="+val);
                }
            }
			
            else
            {
                throw new Exception("try to update a data with lua type:" + LuaAPI.lua_type(L, index));
            }
        }
        
        
		// table cast optimze
		
        
    }
	
	public partial class StaticLuaCallbacks
    {
	    internal static bool __tryArrayGet(Type type, RealStatePtr L, ObjectTranslator translator, object obj, int index)
		{
		
			if (type == typeof(UnityEngine.Vector2[]))
			{
			    UnityEngine.Vector2[] array = obj as UnityEngine.Vector2[];
				translator.PushUnityEngineVector2(L, array[index]);
				return true;
			}
			else if (type == typeof(UnityEngine.Vector3[]))
			{
			    UnityEngine.Vector3[] array = obj as UnityEngine.Vector3[];
				translator.PushUnityEngineVector3(L, array[index]);
				return true;
			}
			else if (type == typeof(UnityEngine.Vector4[]))
			{
			    UnityEngine.Vector4[] array = obj as UnityEngine.Vector4[];
				translator.PushUnityEngineVector4(L, array[index]);
				return true;
			}
			else if (type == typeof(UnityEngine.Color[]))
			{
			    UnityEngine.Color[] array = obj as UnityEngine.Color[];
				translator.PushUnityEngineColor(L, array[index]);
				return true;
			}
			else if (type == typeof(UnityEngine.Quaternion[]))
			{
			    UnityEngine.Quaternion[] array = obj as UnityEngine.Quaternion[];
				translator.PushUnityEngineQuaternion(L, array[index]);
				return true;
			}
			else if (type == typeof(UnityEngine.Ray[]))
			{
			    UnityEngine.Ray[] array = obj as UnityEngine.Ray[];
				translator.PushUnityEngineRay(L, array[index]);
				return true;
			}
			else if (type == typeof(UnityEngine.Bounds[]))
			{
			    UnityEngine.Bounds[] array = obj as UnityEngine.Bounds[];
				translator.PushUnityEngineBounds(L, array[index]);
				return true;
			}
			else if (type == typeof(UnityEngine.Ray2D[]))
			{
			    UnityEngine.Ray2D[] array = obj as UnityEngine.Ray2D[];
				translator.PushUnityEngineRay2D(L, array[index]);
				return true;
			}
			else if (type == typeof(GameFramework.Logging.LogLevel[]))
			{
			    GameFramework.Logging.LogLevel[] array = obj as GameFramework.Logging.LogLevel[];
				translator.PushGameFrameworkLoggingLogLevel(L, array[index]);
				return true;
			}
			else if (type == typeof(GameFramework.Timer.TimerType[]))
			{
			    GameFramework.Timer.TimerType[] array = obj as GameFramework.Timer.TimerType[];
				translator.PushGameFrameworkTimerTimerType(L, array[index]);
				return true;
			}
			else if (type == typeof(GameFramework.Time.TimeBoundaryKind[]))
			{
			    GameFramework.Time.TimeBoundaryKind[] array = obj as GameFramework.Time.TimeBoundaryKind[];
				translator.PushGameFrameworkTimeTimeBoundaryKind(L, array[index]);
				return true;
			}
			else if (type == typeof(GameFramework.Unity.Audio.AudioChannel[]))
			{
			    GameFramework.Unity.Audio.AudioChannel[] array = obj as GameFramework.Unity.Audio.AudioChannel[];
				translator.PushGameFrameworkUnityAudioAudioChannel(L, array[index]);
				return true;
			}
			else if (type == typeof(GameFramework.Unity.Audio.AudioRolloff[]))
			{
			    GameFramework.Unity.Audio.AudioRolloff[] array = obj as GameFramework.Unity.Audio.AudioRolloff[];
				translator.PushGameFrameworkUnityAudioAudioRolloff(L, array[index]);
				return true;
			}
			else if (type == typeof(GameFramework.Unity.UI.UILayer[]))
			{
			    GameFramework.Unity.UI.UILayer[] array = obj as GameFramework.Unity.UI.UILayer[];
				translator.PushGameFrameworkUnityUIUILayer(L, array[index]);
				return true;
			}
			else if (type == typeof(GameFramework.Unity.Scene.SceneTransitionResult[]))
			{
			    GameFramework.Unity.Scene.SceneTransitionResult[] array = obj as GameFramework.Unity.Scene.SceneTransitionResult[];
				translator.PushGameFrameworkUnitySceneSceneTransitionResult(L, array[index]);
				return true;
			}
			else if (type == typeof(GameFramework.Diagnostics.PerformancePressure[]))
			{
			    GameFramework.Diagnostics.PerformancePressure[] array = obj as GameFramework.Diagnostics.PerformancePressure[];
				translator.PushGameFrameworkDiagnosticsPerformancePressure(L, array[index]);
				return true;
			}
			else if (type == typeof(GameFramework.Save.SaveLoadStatus[]))
			{
			    GameFramework.Save.SaveLoadStatus[] array = obj as GameFramework.Save.SaveLoadStatus[];
				translator.PushGameFrameworkSaveSaveLoadStatus(L, array[index]);
				return true;
			}
            return false;
		}
		
		internal static bool __tryArraySet(Type type, RealStatePtr L, ObjectTranslator translator, object obj, int array_idx, int obj_idx)
		{
		
			if (type == typeof(UnityEngine.Vector2[]))
			{
			    UnityEngine.Vector2[] array = obj as UnityEngine.Vector2[];
				translator.Get(L, obj_idx, out array[array_idx]);
				return true;
			}
			else if (type == typeof(UnityEngine.Vector3[]))
			{
			    UnityEngine.Vector3[] array = obj as UnityEngine.Vector3[];
				translator.Get(L, obj_idx, out array[array_idx]);
				return true;
			}
			else if (type == typeof(UnityEngine.Vector4[]))
			{
			    UnityEngine.Vector4[] array = obj as UnityEngine.Vector4[];
				translator.Get(L, obj_idx, out array[array_idx]);
				return true;
			}
			else if (type == typeof(UnityEngine.Color[]))
			{
			    UnityEngine.Color[] array = obj as UnityEngine.Color[];
				translator.Get(L, obj_idx, out array[array_idx]);
				return true;
			}
			else if (type == typeof(UnityEngine.Quaternion[]))
			{
			    UnityEngine.Quaternion[] array = obj as UnityEngine.Quaternion[];
				translator.Get(L, obj_idx, out array[array_idx]);
				return true;
			}
			else if (type == typeof(UnityEngine.Ray[]))
			{
			    UnityEngine.Ray[] array = obj as UnityEngine.Ray[];
				translator.Get(L, obj_idx, out array[array_idx]);
				return true;
			}
			else if (type == typeof(UnityEngine.Bounds[]))
			{
			    UnityEngine.Bounds[] array = obj as UnityEngine.Bounds[];
				translator.Get(L, obj_idx, out array[array_idx]);
				return true;
			}
			else if (type == typeof(UnityEngine.Ray2D[]))
			{
			    UnityEngine.Ray2D[] array = obj as UnityEngine.Ray2D[];
				translator.Get(L, obj_idx, out array[array_idx]);
				return true;
			}
			else if (type == typeof(GameFramework.Logging.LogLevel[]))
			{
			    GameFramework.Logging.LogLevel[] array = obj as GameFramework.Logging.LogLevel[];
				translator.Get(L, obj_idx, out array[array_idx]);
				return true;
			}
			else if (type == typeof(GameFramework.Timer.TimerType[]))
			{
			    GameFramework.Timer.TimerType[] array = obj as GameFramework.Timer.TimerType[];
				translator.Get(L, obj_idx, out array[array_idx]);
				return true;
			}
			else if (type == typeof(GameFramework.Time.TimeBoundaryKind[]))
			{
			    GameFramework.Time.TimeBoundaryKind[] array = obj as GameFramework.Time.TimeBoundaryKind[];
				translator.Get(L, obj_idx, out array[array_idx]);
				return true;
			}
			else if (type == typeof(GameFramework.Unity.Audio.AudioChannel[]))
			{
			    GameFramework.Unity.Audio.AudioChannel[] array = obj as GameFramework.Unity.Audio.AudioChannel[];
				translator.Get(L, obj_idx, out array[array_idx]);
				return true;
			}
			else if (type == typeof(GameFramework.Unity.Audio.AudioRolloff[]))
			{
			    GameFramework.Unity.Audio.AudioRolloff[] array = obj as GameFramework.Unity.Audio.AudioRolloff[];
				translator.Get(L, obj_idx, out array[array_idx]);
				return true;
			}
			else if (type == typeof(GameFramework.Unity.UI.UILayer[]))
			{
			    GameFramework.Unity.UI.UILayer[] array = obj as GameFramework.Unity.UI.UILayer[];
				translator.Get(L, obj_idx, out array[array_idx]);
				return true;
			}
			else if (type == typeof(GameFramework.Unity.Scene.SceneTransitionResult[]))
			{
			    GameFramework.Unity.Scene.SceneTransitionResult[] array = obj as GameFramework.Unity.Scene.SceneTransitionResult[];
				translator.Get(L, obj_idx, out array[array_idx]);
				return true;
			}
			else if (type == typeof(GameFramework.Diagnostics.PerformancePressure[]))
			{
			    GameFramework.Diagnostics.PerformancePressure[] array = obj as GameFramework.Diagnostics.PerformancePressure[];
				translator.Get(L, obj_idx, out array[array_idx]);
				return true;
			}
			else if (type == typeof(GameFramework.Save.SaveLoadStatus[]))
			{
			    GameFramework.Save.SaveLoadStatus[] array = obj as GameFramework.Save.SaveLoadStatus[];
				translator.Get(L, obj_idx, out array[array_idx]);
				return true;
			}
            return false;
		}
	}
}