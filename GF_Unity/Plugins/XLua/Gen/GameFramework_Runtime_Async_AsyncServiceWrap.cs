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
    public class GameFrameworkRuntimeAsyncAsyncServiceWrap 
    {
        public static void __Register(RealStatePtr L)
        {
			ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			System.Type type = typeof(GameFramework.Runtime.Async.AsyncService);
			Utils.BeginObjectRegister(type, L, translator, 0, 0, 0, 0);
			
			
			
			
			
			
			Utils.EndObjectRegister(type, L, translator, null, null,
			    null, null, null);

		    Utils.BeginClassRegister(type, L, __CreateInstance, 13, 3, 0);
			Utils.RegisterFunc(L, Utils.CLS_IDX, "CreateGroup", _m_CreateGroup_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "CancelGroup", _m_CancelGroup_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Delay", _m_Delay_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "DelayFrames", _m_DelayFrames_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "NextFrame", _m_NextFrame_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "RunOnWorker", _m_RunOnWorker_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "WhenAll", _m_WhenAll_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Cancel", _m_Cancel_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "IsPending", _m_IsPending_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Clear", _m_Clear_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Initialize", _m_Initialize_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Shutdown", _m_Shutdown_xlua_st_);
            
			
            
			Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "IsInitialized", _g_get_IsInitialized);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "PendingCount", _g_get_PendingCount);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "Capacity", _g_get_Capacity);
            
			
			
			Utils.EndClassRegister(type, L, translator);
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int __CreateInstance(RealStatePtr L)
        {
            return LuaAPI.luaL_error(L, "GameFramework.Runtime.Async.AsyncService does not have a constructor!");
        }
        
		
        
		
        
        
        
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_CreateGroup_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.CreateGroup(  );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_CancelGroup_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Async.AsyncGroup _group;translator.Get(L, 1, out _group);
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.CancelGroup( _group );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Delay_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 2&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 1)&& translator.Assignable<GameFramework.Async.IAsyncCallback>(L, 2)) 
                {
                    double _seconds = LuaAPI.lua_tonumber(L, 1);
                    GameFramework.Async.IAsyncCallback _callback = (GameFramework.Async.IAsyncCallback)translator.GetObject(L, 2, typeof(GameFramework.Async.IAsyncCallback));
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.Delay( _seconds, _callback );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 2&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 1)&& translator.Assignable<System.Action<GameFramework.Async.AsyncHandle>>(L, 2)) 
                {
                    double _seconds = LuaAPI.lua_tonumber(L, 1);
                    System.Action<GameFramework.Async.AsyncHandle> _handler = translator.GetDelegate<System.Action<GameFramework.Async.AsyncHandle>>(L, 2);
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.Delay( _seconds, _handler );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 2&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 1)&& translator.Assignable<System.Action>(L, 2)) 
                {
                    double _seconds = LuaAPI.lua_tonumber(L, 1);
                    System.Action _action = translator.GetDelegate<System.Action>(L, 2);
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.Delay( _seconds, _action );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 3&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 1)&& translator.Assignable<GameFramework.Async.IAsyncCallback>(L, 2)&& translator.Assignable<GameFramework.Async.AsyncGroup>(L, 3)) 
                {
                    double _seconds = LuaAPI.lua_tonumber(L, 1);
                    GameFramework.Async.IAsyncCallback _callback = (GameFramework.Async.IAsyncCallback)translator.GetObject(L, 2, typeof(GameFramework.Async.IAsyncCallback));
                    GameFramework.Async.AsyncGroup _group;translator.Get(L, 3, out _group);
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.Delay( _seconds, _callback, _group );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 3&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 1)&& translator.Assignable<System.Action<GameFramework.Async.AsyncHandle>>(L, 2)&& translator.Assignable<GameFramework.Async.AsyncGroup>(L, 3)) 
                {
                    double _seconds = LuaAPI.lua_tonumber(L, 1);
                    System.Action<GameFramework.Async.AsyncHandle> _handler = translator.GetDelegate<System.Action<GameFramework.Async.AsyncHandle>>(L, 2);
                    GameFramework.Async.AsyncGroup _group;translator.Get(L, 3, out _group);
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.Delay( _seconds, _handler, _group );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 3&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 1)&& translator.Assignable<System.Action>(L, 2)&& translator.Assignable<GameFramework.Async.AsyncGroup>(L, 3)) 
                {
                    double _seconds = LuaAPI.lua_tonumber(L, 1);
                    System.Action _action = translator.GetDelegate<System.Action>(L, 2);
                    GameFramework.Async.AsyncGroup _group;translator.Get(L, 3, out _group);
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.Delay( _seconds, _action, _group );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Runtime.Async.AsyncService.Delay!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_DelayFrames_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 2&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 1)&& translator.Assignable<GameFramework.Async.IAsyncCallback>(L, 2)) 
                {
                    int _frames = LuaAPI.xlua_tointeger(L, 1);
                    GameFramework.Async.IAsyncCallback _callback = (GameFramework.Async.IAsyncCallback)translator.GetObject(L, 2, typeof(GameFramework.Async.IAsyncCallback));
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.DelayFrames( _frames, _callback );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 2&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 1)&& translator.Assignable<System.Action<GameFramework.Async.AsyncHandle>>(L, 2)) 
                {
                    int _frames = LuaAPI.xlua_tointeger(L, 1);
                    System.Action<GameFramework.Async.AsyncHandle> _handler = translator.GetDelegate<System.Action<GameFramework.Async.AsyncHandle>>(L, 2);
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.DelayFrames( _frames, _handler );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 2&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 1)&& translator.Assignable<System.Action>(L, 2)) 
                {
                    int _frames = LuaAPI.xlua_tointeger(L, 1);
                    System.Action _action = translator.GetDelegate<System.Action>(L, 2);
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.DelayFrames( _frames, _action );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 3&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 1)&& translator.Assignable<GameFramework.Async.IAsyncCallback>(L, 2)&& translator.Assignable<GameFramework.Async.AsyncGroup>(L, 3)) 
                {
                    int _frames = LuaAPI.xlua_tointeger(L, 1);
                    GameFramework.Async.IAsyncCallback _callback = (GameFramework.Async.IAsyncCallback)translator.GetObject(L, 2, typeof(GameFramework.Async.IAsyncCallback));
                    GameFramework.Async.AsyncGroup _group;translator.Get(L, 3, out _group);
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.DelayFrames( _frames, _callback, _group );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 3&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 1)&& translator.Assignable<System.Action<GameFramework.Async.AsyncHandle>>(L, 2)&& translator.Assignable<GameFramework.Async.AsyncGroup>(L, 3)) 
                {
                    int _frames = LuaAPI.xlua_tointeger(L, 1);
                    System.Action<GameFramework.Async.AsyncHandle> _handler = translator.GetDelegate<System.Action<GameFramework.Async.AsyncHandle>>(L, 2);
                    GameFramework.Async.AsyncGroup _group;translator.Get(L, 3, out _group);
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.DelayFrames( _frames, _handler, _group );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 3&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 1)&& translator.Assignable<System.Action>(L, 2)&& translator.Assignable<GameFramework.Async.AsyncGroup>(L, 3)) 
                {
                    int _frames = LuaAPI.xlua_tointeger(L, 1);
                    System.Action _action = translator.GetDelegate<System.Action>(L, 2);
                    GameFramework.Async.AsyncGroup _group;translator.Get(L, 3, out _group);
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.DelayFrames( _frames, _action, _group );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Runtime.Async.AsyncService.DelayFrames!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_NextFrame_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 1&& translator.Assignable<GameFramework.Async.IAsyncCallback>(L, 1)) 
                {
                    GameFramework.Async.IAsyncCallback _callback = (GameFramework.Async.IAsyncCallback)translator.GetObject(L, 1, typeof(GameFramework.Async.IAsyncCallback));
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.NextFrame( _callback );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 1&& translator.Assignable<System.Action<GameFramework.Async.AsyncHandle>>(L, 1)) 
                {
                    System.Action<GameFramework.Async.AsyncHandle> _handler = translator.GetDelegate<System.Action<GameFramework.Async.AsyncHandle>>(L, 1);
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.NextFrame( _handler );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 1&& translator.Assignable<System.Action>(L, 1)) 
                {
                    System.Action _action = translator.GetDelegate<System.Action>(L, 1);
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.NextFrame( _action );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 2&& translator.Assignable<GameFramework.Async.IAsyncCallback>(L, 1)&& translator.Assignable<GameFramework.Async.AsyncGroup>(L, 2)) 
                {
                    GameFramework.Async.IAsyncCallback _callback = (GameFramework.Async.IAsyncCallback)translator.GetObject(L, 1, typeof(GameFramework.Async.IAsyncCallback));
                    GameFramework.Async.AsyncGroup _group;translator.Get(L, 2, out _group);
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.NextFrame( _callback, _group );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 2&& translator.Assignable<System.Action<GameFramework.Async.AsyncHandle>>(L, 1)&& translator.Assignable<GameFramework.Async.AsyncGroup>(L, 2)) 
                {
                    System.Action<GameFramework.Async.AsyncHandle> _handler = translator.GetDelegate<System.Action<GameFramework.Async.AsyncHandle>>(L, 1);
                    GameFramework.Async.AsyncGroup _group;translator.Get(L, 2, out _group);
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.NextFrame( _handler, _group );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 2&& translator.Assignable<System.Action>(L, 1)&& translator.Assignable<GameFramework.Async.AsyncGroup>(L, 2)) 
                {
                    System.Action _action = translator.GetDelegate<System.Action>(L, 1);
                    GameFramework.Async.AsyncGroup _group;translator.Get(L, 2, out _group);
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.NextFrame( _action, _group );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Runtime.Async.AsyncService.NextFrame!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_RunOnWorker_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 2&& translator.Assignable<GameFramework.Async.IWorkerJob>(L, 1)&& translator.Assignable<GameFramework.Async.IAsyncCallback>(L, 2)) 
                {
                    GameFramework.Async.IWorkerJob _job = (GameFramework.Async.IWorkerJob)translator.GetObject(L, 1, typeof(GameFramework.Async.IWorkerJob));
                    GameFramework.Async.IAsyncCallback _callback = (GameFramework.Async.IAsyncCallback)translator.GetObject(L, 2, typeof(GameFramework.Async.IAsyncCallback));
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.RunOnWorker( _job, _callback );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Async.IWorkerJob>(L, 1)&& translator.Assignable<GameFramework.Async.IAsyncCallback>(L, 2)&& translator.Assignable<GameFramework.Async.AsyncGroup>(L, 3)) 
                {
                    GameFramework.Async.IWorkerJob _job = (GameFramework.Async.IWorkerJob)translator.GetObject(L, 1, typeof(GameFramework.Async.IWorkerJob));
                    GameFramework.Async.IAsyncCallback _callback = (GameFramework.Async.IAsyncCallback)translator.GetObject(L, 2, typeof(GameFramework.Async.IAsyncCallback));
                    GameFramework.Async.AsyncGroup _group;translator.Get(L, 3, out _group);
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.RunOnWorker( _job, _callback, _group );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Async.IWorkerJob>(L, 1)&& translator.Assignable<GameFramework.Async.IAsyncCallback>(L, 2)&& translator.Assignable<GameFramework.Threading.TaskPriority>(L, 3)) 
                {
                    GameFramework.Async.IWorkerJob _job = (GameFramework.Async.IWorkerJob)translator.GetObject(L, 1, typeof(GameFramework.Async.IWorkerJob));
                    GameFramework.Async.IAsyncCallback _callback = (GameFramework.Async.IAsyncCallback)translator.GetObject(L, 2, typeof(GameFramework.Async.IAsyncCallback));
                    GameFramework.Threading.TaskPriority _priority;translator.Get(L, 3, out _priority);
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.RunOnWorker( _job, _callback, _priority );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 4&& translator.Assignable<GameFramework.Async.IWorkerJob>(L, 1)&& translator.Assignable<GameFramework.Async.IAsyncCallback>(L, 2)&& translator.Assignable<GameFramework.Async.AsyncGroup>(L, 3)&& translator.Assignable<GameFramework.Threading.TaskPriority>(L, 4)) 
                {
                    GameFramework.Async.IWorkerJob _job = (GameFramework.Async.IWorkerJob)translator.GetObject(L, 1, typeof(GameFramework.Async.IWorkerJob));
                    GameFramework.Async.IAsyncCallback _callback = (GameFramework.Async.IAsyncCallback)translator.GetObject(L, 2, typeof(GameFramework.Async.IAsyncCallback));
                    GameFramework.Async.AsyncGroup _group;translator.Get(L, 3, out _group);
                    GameFramework.Threading.TaskPriority _priority;translator.Get(L, 4, out _priority);
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.RunOnWorker( _job, _callback, _group, _priority );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Runtime.Async.AsyncService.RunOnWorker!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_WhenAll_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Async.AsyncGroup _group;translator.Get(L, 1, out _group);
                    GameFramework.Async.IAsyncCallback _callback = (GameFramework.Async.IAsyncCallback)translator.GetObject(L, 2, typeof(GameFramework.Async.IAsyncCallback));
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.WhenAll( _group, _callback );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Cancel_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Async.AsyncHandle _handle;translator.Get(L, 1, out _handle);
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.Cancel( _handle );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_IsPending_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Async.AsyncHandle _handle;translator.Get(L, 1, out _handle);
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.IsPending( _handle );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Clear_xlua_st_(RealStatePtr L)
        {
		    try {
            
            
            
                
                {
                    
                        var gen_ret = GameFramework.Runtime.Async.AsyncService.Clear(  );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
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
                    GameFramework.Runtime.Async.IAsyncService _service = (GameFramework.Runtime.Async.IAsyncService)translator.GetObject(L, 1, typeof(GameFramework.Runtime.Async.IAsyncService));
                    
                    GameFramework.Runtime.Async.AsyncService.Initialize( _service );
                    
                    
                    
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
                    
                    GameFramework.Runtime.Async.AsyncService.Shutdown(  );
                    
                    
                    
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
            
			    LuaAPI.lua_pushboolean(L, GameFramework.Runtime.Async.AsyncService.IsInitialized);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_PendingCount(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.xlua_pushinteger(L, GameFramework.Runtime.Async.AsyncService.PendingCount);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_Capacity(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.xlua_pushinteger(L, GameFramework.Runtime.Async.AsyncService.Capacity);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        
        
		
		
		
		
    }
}
