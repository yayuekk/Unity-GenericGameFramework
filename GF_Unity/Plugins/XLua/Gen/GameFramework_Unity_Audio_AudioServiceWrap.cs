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
    public class GameFrameworkUnityAudioAudioServiceWrap 
    {
        public static void __Register(RealStatePtr L)
        {
			ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			System.Type type = typeof(GameFramework.Unity.Audio.AudioService);
			Utils.BeginObjectRegister(type, L, translator, 0, 0, 0, 0);
			
			
			
			
			
			
			Utils.EndObjectRegister(type, L, translator, null, null,
			    null, null, null);

		    Utils.BeginClassRegister(type, L, __CreateInstance, 35, 4, 1);
			Utils.RegisterFunc(L, Utils.CLS_IDX, "GetChannelVolume", _m_GetChannelVolume_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "SetChannelVolume", _m_SetChannelVolume_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "CreateMusicGroup", _m_CreateMusicGroup_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "DestroyMusicGroup", _m_DestroyMusicGroup_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "TryGetMusicGroup", _m_TryGetMusicGroup_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "GetMusicGroupVolume", _m_GetMusicGroupVolume_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "SetMusicGroupVolume", _m_SetMusicGroupVolume_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "PlayMusic", _m_PlayMusic_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "StopMusic", _m_StopMusic_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "PauseMusic", _m_PauseMusic_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "ResumeMusic", _m_ResumeMusic_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Play", _m_Play_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "PlayAt", _m_PlayAt_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "PlayFollow", _m_PlayFollow_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "IsPlaying", _m_IsPlaying_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "IsPaused", _m_IsPaused_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Pause", _m_Pause_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Resume", _m_Resume_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Stop", _m_Stop_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "SetVolume", _m_SetVolume_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "FadeTo", _m_FadeTo_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "SetPitch", _m_SetPitch_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "SetPosition", _m_SetPosition_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "SetFollowTarget", _m_SetFollowTarget_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "SetOcclusion", _m_SetOcclusion_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "PauseChannel", _m_PauseChannel_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "ResumeChannel", _m_ResumeChannel_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "StopChannel", _m_StopChannel_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "PauseAll", _m_PauseAll_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "ResumeAll", _m_ResumeAll_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "StopAll", _m_StopAll_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "SetListener", _m_SetListener_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Initialize", _m_Initialize_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Shutdown", _m_Shutdown_xlua_st_);
            
			
            
			Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "IsInitialized", _g_get_IsInitialized);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "MasterVolume", _g_get_MasterVolume);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "PlayingCount", _g_get_PlayingCount);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "MusicGroupCount", _g_get_MusicGroupCount);
            
			Utils.RegisterFunc(L, Utils.CLS_SETTER_IDX, "MasterVolume", _s_set_MasterVolume);
            
			
			Utils.EndClassRegister(type, L, translator);
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int __CreateInstance(RealStatePtr L)
        {
            return LuaAPI.luaL_error(L, "GameFramework.Unity.Audio.AudioService does not have a constructor!");
        }
        
		
        
		
        
        
        
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_GetChannelVolume_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.Audio.AudioChannel _channel;translator.Get(L, 1, out _channel);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.GetChannelVolume( _channel );
                        LuaAPI.lua_pushnumber(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_SetChannelVolume_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.Audio.AudioChannel _channel;translator.Get(L, 1, out _channel);
                    float _volume = (float)LuaAPI.lua_tonumber(L, 2);
                    
                    GameFramework.Unity.Audio.AudioService.SetChannelVolume( _channel, _volume );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_CreateMusicGroup_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 2&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 2)) 
                {
                    string _name = LuaAPI.lua_tostring(L, 1);
                    float _volume = (float)LuaAPI.lua_tonumber(L, 2);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.CreateMusicGroup( _name, _volume );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 1&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)) 
                {
                    string _name = LuaAPI.lua_tostring(L, 1);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.CreateMusicGroup( _name );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Unity.Audio.AudioService.CreateMusicGroup!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_DestroyMusicGroup_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 2&& translator.Assignable<GameFramework.Unity.Audio.AudioMusicGroup>(L, 1)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 2)) 
                {
                    GameFramework.Unity.Audio.AudioMusicGroup _group;translator.Get(L, 1, out _group);
                    float _fadeOutSeconds = (float)LuaAPI.lua_tonumber(L, 2);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.DestroyMusicGroup( _group, _fadeOutSeconds );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 1&& translator.Assignable<GameFramework.Unity.Audio.AudioMusicGroup>(L, 1)) 
                {
                    GameFramework.Unity.Audio.AudioMusicGroup _group;translator.Get(L, 1, out _group);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.DestroyMusicGroup( _group );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Unity.Audio.AudioService.DestroyMusicGroup!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_TryGetMusicGroup_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    string _name = LuaAPI.lua_tostring(L, 1);
                    GameFramework.Unity.Audio.AudioMusicGroup _group;
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.TryGetMusicGroup( _name, out _group );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    translator.Push(L, _group);
                        
                    
                    
                    
                    return 2;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_GetMusicGroupVolume_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.Audio.AudioMusicGroup _group;translator.Get(L, 1, out _group);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.GetMusicGroupVolume( _group );
                        LuaAPI.lua_pushnumber(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_SetMusicGroupVolume_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.Audio.AudioMusicGroup _group;translator.Get(L, 1, out _group);
                    float _volume = (float)LuaAPI.lua_tonumber(L, 2);
                    
                    GameFramework.Unity.Audio.AudioService.SetMusicGroupVolume( _group, _volume );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_PlayMusic_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 5&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& translator.Assignable<GameFramework.Unity.Audio.AudioMusicGroup>(L, 2)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 3)&& LuaTypes.LUA_TBOOLEAN == LuaAPI.lua_type(L, 4)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 5)) 
                {
                    string _clipKey = LuaAPI.lua_tostring(L, 1);
                    GameFramework.Unity.Audio.AudioMusicGroup _group;translator.Get(L, 2, out _group);
                    float _volume = (float)LuaAPI.lua_tonumber(L, 3);
                    bool _loop = LuaAPI.lua_toboolean(L, 4);
                    float _fadeInSeconds = (float)LuaAPI.lua_tonumber(L, 5);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.PlayMusic( _clipKey, _group, _volume, _loop, _fadeInSeconds );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 4&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& translator.Assignable<GameFramework.Unity.Audio.AudioMusicGroup>(L, 2)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 3)&& LuaTypes.LUA_TBOOLEAN == LuaAPI.lua_type(L, 4)) 
                {
                    string _clipKey = LuaAPI.lua_tostring(L, 1);
                    GameFramework.Unity.Audio.AudioMusicGroup _group;translator.Get(L, 2, out _group);
                    float _volume = (float)LuaAPI.lua_tonumber(L, 3);
                    bool _loop = LuaAPI.lua_toboolean(L, 4);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.PlayMusic( _clipKey, _group, _volume, _loop );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 3&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& translator.Assignable<GameFramework.Unity.Audio.AudioMusicGroup>(L, 2)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 3)) 
                {
                    string _clipKey = LuaAPI.lua_tostring(L, 1);
                    GameFramework.Unity.Audio.AudioMusicGroup _group;translator.Get(L, 2, out _group);
                    float _volume = (float)LuaAPI.lua_tonumber(L, 3);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.PlayMusic( _clipKey, _group, _volume );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 2&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& translator.Assignable<GameFramework.Unity.Audio.AudioMusicGroup>(L, 2)) 
                {
                    string _clipKey = LuaAPI.lua_tostring(L, 1);
                    GameFramework.Unity.Audio.AudioMusicGroup _group;translator.Get(L, 2, out _group);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.PlayMusic( _clipKey, _group );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 5&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& (LuaAPI.lua_isnil(L, 2) || LuaAPI.lua_type(L, 2) == LuaTypes.LUA_TSTRING)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 3)&& LuaTypes.LUA_TBOOLEAN == LuaAPI.lua_type(L, 4)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 5)) 
                {
                    string _clipKey = LuaAPI.lua_tostring(L, 1);
                    string _groupName = LuaAPI.lua_tostring(L, 2);
                    float _volume = (float)LuaAPI.lua_tonumber(L, 3);
                    bool _loop = LuaAPI.lua_toboolean(L, 4);
                    float _fadeInSeconds = (float)LuaAPI.lua_tonumber(L, 5);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.PlayMusic( _clipKey, _groupName, _volume, _loop, _fadeInSeconds );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 4&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& (LuaAPI.lua_isnil(L, 2) || LuaAPI.lua_type(L, 2) == LuaTypes.LUA_TSTRING)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 3)&& LuaTypes.LUA_TBOOLEAN == LuaAPI.lua_type(L, 4)) 
                {
                    string _clipKey = LuaAPI.lua_tostring(L, 1);
                    string _groupName = LuaAPI.lua_tostring(L, 2);
                    float _volume = (float)LuaAPI.lua_tonumber(L, 3);
                    bool _loop = LuaAPI.lua_toboolean(L, 4);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.PlayMusic( _clipKey, _groupName, _volume, _loop );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 3&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& (LuaAPI.lua_isnil(L, 2) || LuaAPI.lua_type(L, 2) == LuaTypes.LUA_TSTRING)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 3)) 
                {
                    string _clipKey = LuaAPI.lua_tostring(L, 1);
                    string _groupName = LuaAPI.lua_tostring(L, 2);
                    float _volume = (float)LuaAPI.lua_tonumber(L, 3);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.PlayMusic( _clipKey, _groupName, _volume );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 2&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& (LuaAPI.lua_isnil(L, 2) || LuaAPI.lua_type(L, 2) == LuaTypes.LUA_TSTRING)) 
                {
                    string _clipKey = LuaAPI.lua_tostring(L, 1);
                    string _groupName = LuaAPI.lua_tostring(L, 2);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.PlayMusic( _clipKey, _groupName );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Unity.Audio.AudioService.PlayMusic!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_StopMusic_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 2&& translator.Assignable<GameFramework.Unity.Audio.AudioMusicGroup>(L, 1)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 2)) 
                {
                    GameFramework.Unity.Audio.AudioMusicGroup _group;translator.Get(L, 1, out _group);
                    float _fadeOutSeconds = (float)LuaAPI.lua_tonumber(L, 2);
                    
                    GameFramework.Unity.Audio.AudioService.StopMusic( _group, _fadeOutSeconds );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 1&& translator.Assignable<GameFramework.Unity.Audio.AudioMusicGroup>(L, 1)) 
                {
                    GameFramework.Unity.Audio.AudioMusicGroup _group;translator.Get(L, 1, out _group);
                    
                    GameFramework.Unity.Audio.AudioService.StopMusic( _group );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 2&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 2)) 
                {
                    string _groupName = LuaAPI.lua_tostring(L, 1);
                    float _fadeOutSeconds = (float)LuaAPI.lua_tonumber(L, 2);
                    
                    GameFramework.Unity.Audio.AudioService.StopMusic( _groupName, _fadeOutSeconds );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 1&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)) 
                {
                    string _groupName = LuaAPI.lua_tostring(L, 1);
                    
                    GameFramework.Unity.Audio.AudioService.StopMusic( _groupName );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Unity.Audio.AudioService.StopMusic!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_PauseMusic_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 1&& translator.Assignable<GameFramework.Unity.Audio.AudioMusicGroup>(L, 1)) 
                {
                    GameFramework.Unity.Audio.AudioMusicGroup _group;translator.Get(L, 1, out _group);
                    
                    GameFramework.Unity.Audio.AudioService.PauseMusic( _group );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 1&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)) 
                {
                    string _groupName = LuaAPI.lua_tostring(L, 1);
                    
                    GameFramework.Unity.Audio.AudioService.PauseMusic( _groupName );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Unity.Audio.AudioService.PauseMusic!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_ResumeMusic_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 1&& translator.Assignable<GameFramework.Unity.Audio.AudioMusicGroup>(L, 1)) 
                {
                    GameFramework.Unity.Audio.AudioMusicGroup _group;translator.Get(L, 1, out _group);
                    
                    GameFramework.Unity.Audio.AudioService.ResumeMusic( _group );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 1&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)) 
                {
                    string _groupName = LuaAPI.lua_tostring(L, 1);
                    
                    GameFramework.Unity.Audio.AudioService.ResumeMusic( _groupName );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Unity.Audio.AudioService.ResumeMusic!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Play_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 5&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& translator.Assignable<GameFramework.Unity.Audio.AudioChannel>(L, 2)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 3)&& LuaTypes.LUA_TBOOLEAN == LuaAPI.lua_type(L, 4)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 5)) 
                {
                    string _clipKey = LuaAPI.lua_tostring(L, 1);
                    GameFramework.Unity.Audio.AudioChannel _channel;translator.Get(L, 2, out _channel);
                    float _volume = (float)LuaAPI.lua_tonumber(L, 3);
                    bool _loop = LuaAPI.lua_toboolean(L, 4);
                    float _fadeInSeconds = (float)LuaAPI.lua_tonumber(L, 5);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.Play( _clipKey, _channel, _volume, _loop, _fadeInSeconds );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 4&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& translator.Assignable<GameFramework.Unity.Audio.AudioChannel>(L, 2)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 3)&& LuaTypes.LUA_TBOOLEAN == LuaAPI.lua_type(L, 4)) 
                {
                    string _clipKey = LuaAPI.lua_tostring(L, 1);
                    GameFramework.Unity.Audio.AudioChannel _channel;translator.Get(L, 2, out _channel);
                    float _volume = (float)LuaAPI.lua_tonumber(L, 3);
                    bool _loop = LuaAPI.lua_toboolean(L, 4);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.Play( _clipKey, _channel, _volume, _loop );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 3&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& translator.Assignable<GameFramework.Unity.Audio.AudioChannel>(L, 2)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 3)) 
                {
                    string _clipKey = LuaAPI.lua_tostring(L, 1);
                    GameFramework.Unity.Audio.AudioChannel _channel;translator.Get(L, 2, out _channel);
                    float _volume = (float)LuaAPI.lua_tonumber(L, 3);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.Play( _clipKey, _channel, _volume );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 2&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& translator.Assignable<GameFramework.Unity.Audio.AudioChannel>(L, 2)) 
                {
                    string _clipKey = LuaAPI.lua_tostring(L, 1);
                    GameFramework.Unity.Audio.AudioChannel _channel;translator.Get(L, 2, out _channel);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.Play( _clipKey, _channel );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Unity.Audio.AudioService.Play!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_PlayAt_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 6&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& translator.Assignable<UnityEngine.Vector3>(L, 2)&& translator.Assignable<GameFramework.Unity.Audio.AudioChannel>(L, 3)&& translator.Assignable<GameFramework.Unity.Audio.AudioSpatialSettings>(L, 4)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 5)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 6)) 
                {
                    string _clipKey = LuaAPI.lua_tostring(L, 1);
                    UnityEngine.Vector3 _position;translator.Get(L, 2, out _position);
                    GameFramework.Unity.Audio.AudioChannel _channel;translator.Get(L, 3, out _channel);
                    GameFramework.Unity.Audio.AudioSpatialSettings _spatial;translator.Get(L, 4, out _spatial);
                    float _volume = (float)LuaAPI.lua_tonumber(L, 5);
                    float _fadeInSeconds = (float)LuaAPI.lua_tonumber(L, 6);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.PlayAt( _clipKey, _position, _channel, _spatial, _volume, _fadeInSeconds );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 5&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& translator.Assignable<UnityEngine.Vector3>(L, 2)&& translator.Assignable<GameFramework.Unity.Audio.AudioChannel>(L, 3)&& translator.Assignable<GameFramework.Unity.Audio.AudioSpatialSettings>(L, 4)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 5)) 
                {
                    string _clipKey = LuaAPI.lua_tostring(L, 1);
                    UnityEngine.Vector3 _position;translator.Get(L, 2, out _position);
                    GameFramework.Unity.Audio.AudioChannel _channel;translator.Get(L, 3, out _channel);
                    GameFramework.Unity.Audio.AudioSpatialSettings _spatial;translator.Get(L, 4, out _spatial);
                    float _volume = (float)LuaAPI.lua_tonumber(L, 5);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.PlayAt( _clipKey, _position, _channel, _spatial, _volume );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 4&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& translator.Assignable<UnityEngine.Vector3>(L, 2)&& translator.Assignable<GameFramework.Unity.Audio.AudioChannel>(L, 3)&& translator.Assignable<GameFramework.Unity.Audio.AudioSpatialSettings>(L, 4)) 
                {
                    string _clipKey = LuaAPI.lua_tostring(L, 1);
                    UnityEngine.Vector3 _position;translator.Get(L, 2, out _position);
                    GameFramework.Unity.Audio.AudioChannel _channel;translator.Get(L, 3, out _channel);
                    GameFramework.Unity.Audio.AudioSpatialSettings _spatial;translator.Get(L, 4, out _spatial);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.PlayAt( _clipKey, _position, _channel, _spatial );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Unity.Audio.AudioService.PlayAt!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_PlayFollow_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 6&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& translator.Assignable<UnityEngine.Transform>(L, 2)&& translator.Assignable<GameFramework.Unity.Audio.AudioChannel>(L, 3)&& translator.Assignable<GameFramework.Unity.Audio.AudioSpatialSettings>(L, 4)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 5)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 6)) 
                {
                    string _clipKey = LuaAPI.lua_tostring(L, 1);
                    UnityEngine.Transform _target = (UnityEngine.Transform)translator.GetObject(L, 2, typeof(UnityEngine.Transform));
                    GameFramework.Unity.Audio.AudioChannel _channel;translator.Get(L, 3, out _channel);
                    GameFramework.Unity.Audio.AudioSpatialSettings _spatial;translator.Get(L, 4, out _spatial);
                    float _volume = (float)LuaAPI.lua_tonumber(L, 5);
                    float _fadeInSeconds = (float)LuaAPI.lua_tonumber(L, 6);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.PlayFollow( _clipKey, _target, _channel, _spatial, _volume, _fadeInSeconds );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 5&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& translator.Assignable<UnityEngine.Transform>(L, 2)&& translator.Assignable<GameFramework.Unity.Audio.AudioChannel>(L, 3)&& translator.Assignable<GameFramework.Unity.Audio.AudioSpatialSettings>(L, 4)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 5)) 
                {
                    string _clipKey = LuaAPI.lua_tostring(L, 1);
                    UnityEngine.Transform _target = (UnityEngine.Transform)translator.GetObject(L, 2, typeof(UnityEngine.Transform));
                    GameFramework.Unity.Audio.AudioChannel _channel;translator.Get(L, 3, out _channel);
                    GameFramework.Unity.Audio.AudioSpatialSettings _spatial;translator.Get(L, 4, out _spatial);
                    float _volume = (float)LuaAPI.lua_tonumber(L, 5);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.PlayFollow( _clipKey, _target, _channel, _spatial, _volume );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 4&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& translator.Assignable<UnityEngine.Transform>(L, 2)&& translator.Assignable<GameFramework.Unity.Audio.AudioChannel>(L, 3)&& translator.Assignable<GameFramework.Unity.Audio.AudioSpatialSettings>(L, 4)) 
                {
                    string _clipKey = LuaAPI.lua_tostring(L, 1);
                    UnityEngine.Transform _target = (UnityEngine.Transform)translator.GetObject(L, 2, typeof(UnityEngine.Transform));
                    GameFramework.Unity.Audio.AudioChannel _channel;translator.Get(L, 3, out _channel);
                    GameFramework.Unity.Audio.AudioSpatialSettings _spatial;translator.Get(L, 4, out _spatial);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.PlayFollow( _clipKey, _target, _channel, _spatial );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Unity.Audio.AudioService.PlayFollow!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_IsPlaying_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.Audio.AudioHandle _handle;translator.Get(L, 1, out _handle);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.IsPlaying( _handle );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_IsPaused_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.Audio.AudioHandle _handle;translator.Get(L, 1, out _handle);
                    
                        var gen_ret = GameFramework.Unity.Audio.AudioService.IsPaused( _handle );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Pause_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.Audio.AudioHandle _handle;translator.Get(L, 1, out _handle);
                    
                    GameFramework.Unity.Audio.AudioService.Pause( _handle );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Resume_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.Audio.AudioHandle _handle;translator.Get(L, 1, out _handle);
                    
                    GameFramework.Unity.Audio.AudioService.Resume( _handle );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Stop_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 2&& translator.Assignable<GameFramework.Unity.Audio.AudioHandle>(L, 1)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 2)) 
                {
                    GameFramework.Unity.Audio.AudioHandle _handle;translator.Get(L, 1, out _handle);
                    float _fadeOutSeconds = (float)LuaAPI.lua_tonumber(L, 2);
                    
                    GameFramework.Unity.Audio.AudioService.Stop( _handle, _fadeOutSeconds );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 1&& translator.Assignable<GameFramework.Unity.Audio.AudioHandle>(L, 1)) 
                {
                    GameFramework.Unity.Audio.AudioHandle _handle;translator.Get(L, 1, out _handle);
                    
                    GameFramework.Unity.Audio.AudioService.Stop( _handle );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Unity.Audio.AudioService.Stop!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_SetVolume_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.Audio.AudioHandle _handle;translator.Get(L, 1, out _handle);
                    float _volume = (float)LuaAPI.lua_tonumber(L, 2);
                    
                    GameFramework.Unity.Audio.AudioService.SetVolume( _handle, _volume );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_FadeTo_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.Audio.AudioHandle _handle;translator.Get(L, 1, out _handle);
                    float _volume = (float)LuaAPI.lua_tonumber(L, 2);
                    float _durationSeconds = (float)LuaAPI.lua_tonumber(L, 3);
                    
                    GameFramework.Unity.Audio.AudioService.FadeTo( _handle, _volume, _durationSeconds );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_SetPitch_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.Audio.AudioHandle _handle;translator.Get(L, 1, out _handle);
                    float _pitch = (float)LuaAPI.lua_tonumber(L, 2);
                    
                    GameFramework.Unity.Audio.AudioService.SetPitch( _handle, _pitch );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_SetPosition_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.Audio.AudioHandle _handle;translator.Get(L, 1, out _handle);
                    UnityEngine.Vector3 _position;translator.Get(L, 2, out _position);
                    
                    GameFramework.Unity.Audio.AudioService.SetPosition( _handle, _position );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_SetFollowTarget_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.Audio.AudioHandle _handle;translator.Get(L, 1, out _handle);
                    UnityEngine.Transform _target = (UnityEngine.Transform)translator.GetObject(L, 2, typeof(UnityEngine.Transform));
                    
                    GameFramework.Unity.Audio.AudioService.SetFollowTarget( _handle, _target );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_SetOcclusion_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.Audio.AudioHandle _handle;translator.Get(L, 1, out _handle);
                    bool _enabled = LuaAPI.lua_toboolean(L, 2);
                    
                    GameFramework.Unity.Audio.AudioService.SetOcclusion( _handle, _enabled );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_PauseChannel_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.Audio.AudioChannel _channel;translator.Get(L, 1, out _channel);
                    
                    GameFramework.Unity.Audio.AudioService.PauseChannel( _channel );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_ResumeChannel_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.Audio.AudioChannel _channel;translator.Get(L, 1, out _channel);
                    
                    GameFramework.Unity.Audio.AudioService.ResumeChannel( _channel );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_StopChannel_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 2&& translator.Assignable<GameFramework.Unity.Audio.AudioChannel>(L, 1)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 2)) 
                {
                    GameFramework.Unity.Audio.AudioChannel _channel;translator.Get(L, 1, out _channel);
                    float _fadeOutSeconds = (float)LuaAPI.lua_tonumber(L, 2);
                    
                    GameFramework.Unity.Audio.AudioService.StopChannel( _channel, _fadeOutSeconds );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 1&& translator.Assignable<GameFramework.Unity.Audio.AudioChannel>(L, 1)) 
                {
                    GameFramework.Unity.Audio.AudioChannel _channel;translator.Get(L, 1, out _channel);
                    
                    GameFramework.Unity.Audio.AudioService.StopChannel( _channel );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Unity.Audio.AudioService.StopChannel!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_PauseAll_xlua_st_(RealStatePtr L)
        {
		    try {
            
            
            
                
                {
                    
                    GameFramework.Unity.Audio.AudioService.PauseAll(  );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_ResumeAll_xlua_st_(RealStatePtr L)
        {
		    try {
            
            
            
                
                {
                    
                    GameFramework.Unity.Audio.AudioService.ResumeAll(  );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_StopAll_xlua_st_(RealStatePtr L)
        {
		    try {
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 1&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 1)) 
                {
                    float _fadeOutSeconds = (float)LuaAPI.lua_tonumber(L, 1);
                    
                    GameFramework.Unity.Audio.AudioService.StopAll( _fadeOutSeconds );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 0) 
                {
                    
                    GameFramework.Unity.Audio.AudioService.StopAll(  );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Unity.Audio.AudioService.StopAll!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_SetListener_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    UnityEngine.Transform _listener = (UnityEngine.Transform)translator.GetObject(L, 1, typeof(UnityEngine.Transform));
                    
                    GameFramework.Unity.Audio.AudioService.SetListener( _listener );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Initialize_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.Audio.IAudioService _service = (GameFramework.Unity.Audio.IAudioService)translator.GetObject(L, 1, typeof(GameFramework.Unity.Audio.IAudioService));
                    
                    GameFramework.Unity.Audio.AudioService.Initialize( _service );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Shutdown_xlua_st_(RealStatePtr L)
        {
		    try {
            
            
            
                
                {
                    
                    GameFramework.Unity.Audio.AudioService.Shutdown(  );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        
        
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_IsInitialized(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.lua_pushboolean(L, GameFramework.Unity.Audio.AudioService.IsInitialized);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_MasterVolume(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.lua_pushnumber(L, GameFramework.Unity.Audio.AudioService.MasterVolume);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_PlayingCount(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.xlua_pushinteger(L, GameFramework.Unity.Audio.AudioService.PlayingCount);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_MusicGroupCount(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.xlua_pushinteger(L, GameFramework.Unity.Audio.AudioService.MusicGroupCount);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _s_set_MasterVolume(RealStatePtr L)
        {
		    try {
                
			    GameFramework.Unity.Audio.AudioService.MasterVolume = (float)LuaAPI.lua_tonumber(L, 1);
            
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 0;
        }
        
		
		
		
		
    }
}
