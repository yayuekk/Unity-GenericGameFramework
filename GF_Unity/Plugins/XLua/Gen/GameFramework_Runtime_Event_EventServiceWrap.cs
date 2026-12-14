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
    public class GameFrameworkRuntimeEventEventServiceWrap 
    {
        public static void __Register(RealStatePtr L)
        {
			ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			System.Type type = typeof(GameFramework.Runtime.Event.EventService);
			Utils.BeginObjectRegister(type, L, translator, 0, 0, 0, 0);
			
			
			
			
			
			
			Utils.EndObjectRegister(type, L, translator, null, null,
			    null, null, null);

		    Utils.BeginClassRegister(type, L, __CreateInstance, 12, 8, 0);
			Utils.RegisterFunc(L, Utils.CLS_IDX, "Subscribe", _m_Subscribe_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Cancel", _m_Cancel_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "IsSubscriptionActive", _m_IsSubscriptionActive_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Publish", _m_Publish_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Enqueue", _m_Enqueue_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Schedule", _m_Schedule_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "When", _m_When_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "IsPending", _m_IsPending_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Clear", _m_Clear_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Initialize", _m_Initialize_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Shutdown", _m_Shutdown_xlua_st_);
            
			
            
			Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "IsInitialized", _g_get_IsInitialized);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "SubscriptionCount", _g_get_SubscriptionCount);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "QueuedEventCount", _g_get_QueuedEventCount);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "DelayedEventCount", _g_get_DelayedEventCount);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "ConditionalEventCount", _g_get_ConditionalEventCount);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "TotalDispatched", _g_get_TotalDispatched);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "LoopRejectCount", _g_get_LoopRejectCount);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "DeadOwnerRemovalCount", _g_get_DeadOwnerRemovalCount);
            
			
			
			Utils.EndClassRegister(type, L, translator);
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int __CreateInstance(RealStatePtr L)
        {
            return LuaAPI.luaL_error(L, "GameFramework.Runtime.Event.EventService does not have a constructor!");
        }
        
		
        
		
        
        
        
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Subscribe_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 2&& translator.Assignable<GameFramework.Tag.TagId>(L, 1)&& translator.Assignable<GameFramework.Event.IEventListener>(L, 2)) 
                {
                    GameFramework.Tag.TagId _topic;translator.Get(L, 1, out _topic);
                    GameFramework.Event.IEventListener _listener = (GameFramework.Event.IEventListener)translator.GetObject(L, 2, typeof(GameFramework.Event.IEventListener));
                    
                        var gen_ret = GameFramework.Runtime.Event.EventService.Subscribe( _topic, _listener );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Tag.TagId>(L, 1)&& translator.Assignable<GameFramework.Event.IEventListener>(L, 2)&& translator.Assignable<object>(L, 3)) 
                {
                    GameFramework.Tag.TagId _topic;translator.Get(L, 1, out _topic);
                    GameFramework.Event.IEventListener _listener = (GameFramework.Event.IEventListener)translator.GetObject(L, 2, typeof(GameFramework.Event.IEventListener));
                    object _owner = translator.GetObject(L, 3, typeof(object));
                    
                        var gen_ret = GameFramework.Runtime.Event.EventService.Subscribe( _topic, _listener, _owner );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Runtime.Event.EventService.Subscribe!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Cancel_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 1&& translator.Assignable<GameFramework.Event.EventSubscription>(L, 1)) 
                {
                    GameFramework.Event.EventSubscription _subscription;translator.Get(L, 1, out _subscription);
                    
                        var gen_ret = GameFramework.Runtime.Event.EventService.Cancel( _subscription );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 1&& translator.Assignable<GameFramework.Event.EventHandle>(L, 1)) 
                {
                    GameFramework.Event.EventHandle _handle;translator.Get(L, 1, out _handle);
                    
                        var gen_ret = GameFramework.Runtime.Event.EventService.Cancel( _handle );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Runtime.Event.EventService.Cancel!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_IsSubscriptionActive_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Event.EventSubscription _subscription;translator.Get(L, 1, out _subscription);
                    
                        var gen_ret = GameFramework.Runtime.Event.EventService.IsSubscriptionActive( _subscription );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Publish_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 1&& translator.Assignable<GameFramework.Tag.TagId>(L, 1)) 
                {
                    GameFramework.Tag.TagId _topic;translator.Get(L, 1, out _topic);
                    
                        var gen_ret = GameFramework.Runtime.Event.EventService.Publish( _topic );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 2&& translator.Assignable<GameFramework.Tag.TagId>(L, 1)&& translator.Assignable<GameFramework.Event.EventData>(L, 2)) 
                {
                    GameFramework.Tag.TagId _topic;translator.Get(L, 1, out _topic);
                    GameFramework.Event.EventData _data;translator.Get(L, 2, out _data);
                    
                        var gen_ret = GameFramework.Runtime.Event.EventService.Publish( _topic, _data );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    translator.Push(L, _data);
                        translator.Update(L, 2, _data);
                        
                    
                    
                    
                    return 2;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Runtime.Event.EventService.Publish!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Enqueue_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 2&& translator.Assignable<GameFramework.Tag.TagId>(L, 1)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 2)) 
                {
                    GameFramework.Tag.TagId _topic;translator.Get(L, 1, out _topic);
                    int _weight = LuaAPI.xlua_tointeger(L, 2);
                    
                        var gen_ret = GameFramework.Runtime.Event.EventService.Enqueue( _topic, _weight );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Tag.TagId>(L, 1)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 2)&& translator.Assignable<GameFramework.Event.EventData>(L, 3)) 
                {
                    GameFramework.Tag.TagId _topic;translator.Get(L, 1, out _topic);
                    int _weight = LuaAPI.xlua_tointeger(L, 2);
                    GameFramework.Event.EventData _data;translator.Get(L, 3, out _data);
                    
                        var gen_ret = GameFramework.Runtime.Event.EventService.Enqueue( _topic, _weight, _data );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    translator.Push(L, _data);
                        translator.Update(L, 3, _data);
                        
                    
                    
                    
                    return 2;
                }
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Tag.TagId>(L, 1)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 2)&& translator.Assignable<object>(L, 3)) 
                {
                    GameFramework.Tag.TagId _topic;translator.Get(L, 1, out _topic);
                    int _weight = LuaAPI.xlua_tointeger(L, 2);
                    object _owner = translator.GetObject(L, 3, typeof(object));
                    
                        var gen_ret = GameFramework.Runtime.Event.EventService.Enqueue( _topic, _weight, _owner );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 4&& translator.Assignable<GameFramework.Tag.TagId>(L, 1)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 2)&& translator.Assignable<object>(L, 3)&& translator.Assignable<GameFramework.Event.EventData>(L, 4)) 
                {
                    GameFramework.Tag.TagId _topic;translator.Get(L, 1, out _topic);
                    int _weight = LuaAPI.xlua_tointeger(L, 2);
                    object _owner = translator.GetObject(L, 3, typeof(object));
                    GameFramework.Event.EventData _data;translator.Get(L, 4, out _data);
                    
                        var gen_ret = GameFramework.Runtime.Event.EventService.Enqueue( _topic, _weight, _owner, _data );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    translator.Push(L, _data);
                        translator.Update(L, 4, _data);
                        
                    
                    
                    
                    return 2;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Runtime.Event.EventService.Enqueue!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Schedule_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Tag.TagId>(L, 1)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 2)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 3)) 
                {
                    GameFramework.Tag.TagId _topic;translator.Get(L, 1, out _topic);
                    double _delaySeconds = LuaAPI.lua_tonumber(L, 2);
                    int _weight = LuaAPI.xlua_tointeger(L, 3);
                    
                        var gen_ret = GameFramework.Runtime.Event.EventService.Schedule( _topic, _delaySeconds, _weight );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 4&& translator.Assignable<GameFramework.Tag.TagId>(L, 1)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 2)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 3)&& translator.Assignable<GameFramework.Event.EventData>(L, 4)) 
                {
                    GameFramework.Tag.TagId _topic;translator.Get(L, 1, out _topic);
                    double _delaySeconds = LuaAPI.lua_tonumber(L, 2);
                    int _weight = LuaAPI.xlua_tointeger(L, 3);
                    GameFramework.Event.EventData _data;translator.Get(L, 4, out _data);
                    
                        var gen_ret = GameFramework.Runtime.Event.EventService.Schedule( _topic, _delaySeconds, _weight, _data );
                        translator.Push(L, gen_ret);
                    translator.Push(L, _data);
                        translator.Update(L, 4, _data);
                        
                    
                    
                    
                    return 2;
                }
                if(gen_param_count == 4&& translator.Assignable<GameFramework.Tag.TagId>(L, 1)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 2)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 3)&& translator.Assignable<object>(L, 4)) 
                {
                    GameFramework.Tag.TagId _topic;translator.Get(L, 1, out _topic);
                    double _delaySeconds = LuaAPI.lua_tonumber(L, 2);
                    int _weight = LuaAPI.xlua_tointeger(L, 3);
                    object _owner = translator.GetObject(L, 4, typeof(object));
                    
                        var gen_ret = GameFramework.Runtime.Event.EventService.Schedule( _topic, _delaySeconds, _weight, _owner );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 5&& translator.Assignable<GameFramework.Tag.TagId>(L, 1)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 2)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 3)&& translator.Assignable<object>(L, 4)&& translator.Assignable<GameFramework.Event.EventData>(L, 5)) 
                {
                    GameFramework.Tag.TagId _topic;translator.Get(L, 1, out _topic);
                    double _delaySeconds = LuaAPI.lua_tonumber(L, 2);
                    int _weight = LuaAPI.xlua_tointeger(L, 3);
                    object _owner = translator.GetObject(L, 4, typeof(object));
                    GameFramework.Event.EventData _data;translator.Get(L, 5, out _data);
                    
                        var gen_ret = GameFramework.Runtime.Event.EventService.Schedule( _topic, _delaySeconds, _weight, _owner, _data );
                        translator.Push(L, gen_ret);
                    translator.Push(L, _data);
                        translator.Update(L, 5, _data);
                        
                    
                    
                    
                    return 2;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Runtime.Event.EventService.Schedule!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_When_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Tag.TagId>(L, 1)&& translator.Assignable<GameFramework.Event.IEventCondition>(L, 2)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 3)) 
                {
                    GameFramework.Tag.TagId _topic;translator.Get(L, 1, out _topic);
                    GameFramework.Event.IEventCondition _condition = (GameFramework.Event.IEventCondition)translator.GetObject(L, 2, typeof(GameFramework.Event.IEventCondition));
                    int _weight = LuaAPI.xlua_tointeger(L, 3);
                    
                        var gen_ret = GameFramework.Runtime.Event.EventService.When( _topic, _condition, _weight );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 4&& translator.Assignable<GameFramework.Tag.TagId>(L, 1)&& translator.Assignable<GameFramework.Event.IEventCondition>(L, 2)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 3)&& translator.Assignable<GameFramework.Event.EventData>(L, 4)) 
                {
                    GameFramework.Tag.TagId _topic;translator.Get(L, 1, out _topic);
                    GameFramework.Event.IEventCondition _condition = (GameFramework.Event.IEventCondition)translator.GetObject(L, 2, typeof(GameFramework.Event.IEventCondition));
                    int _weight = LuaAPI.xlua_tointeger(L, 3);
                    GameFramework.Event.EventData _data;translator.Get(L, 4, out _data);
                    
                        var gen_ret = GameFramework.Runtime.Event.EventService.When( _topic, _condition, _weight, _data );
                        translator.Push(L, gen_ret);
                    translator.Push(L, _data);
                        translator.Update(L, 4, _data);
                        
                    
                    
                    
                    return 2;
                }
                if(gen_param_count == 4&& translator.Assignable<GameFramework.Tag.TagId>(L, 1)&& translator.Assignable<GameFramework.Event.IEventCondition>(L, 2)&& translator.Assignable<object>(L, 3)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 4)) 
                {
                    GameFramework.Tag.TagId _topic;translator.Get(L, 1, out _topic);
                    GameFramework.Event.IEventCondition _condition = (GameFramework.Event.IEventCondition)translator.GetObject(L, 2, typeof(GameFramework.Event.IEventCondition));
                    object _owner = translator.GetObject(L, 3, typeof(object));
                    int _weight = LuaAPI.xlua_tointeger(L, 4);
                    
                        var gen_ret = GameFramework.Runtime.Event.EventService.When( _topic, _condition, _owner, _weight );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 5&& translator.Assignable<GameFramework.Tag.TagId>(L, 1)&& translator.Assignable<GameFramework.Event.IEventCondition>(L, 2)&& translator.Assignable<object>(L, 3)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 4)&& translator.Assignable<GameFramework.Event.EventData>(L, 5)) 
                {
                    GameFramework.Tag.TagId _topic;translator.Get(L, 1, out _topic);
                    GameFramework.Event.IEventCondition _condition = (GameFramework.Event.IEventCondition)translator.GetObject(L, 2, typeof(GameFramework.Event.IEventCondition));
                    object _owner = translator.GetObject(L, 3, typeof(object));
                    int _weight = LuaAPI.xlua_tointeger(L, 4);
                    GameFramework.Event.EventData _data;translator.Get(L, 5, out _data);
                    
                        var gen_ret = GameFramework.Runtime.Event.EventService.When( _topic, _condition, _owner, _weight, _data );
                        translator.Push(L, gen_ret);
                    translator.Push(L, _data);
                        translator.Update(L, 5, _data);
                        
                    
                    
                    
                    return 2;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Runtime.Event.EventService.When!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_IsPending_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Event.EventHandle _handle;translator.Get(L, 1, out _handle);
                    
                        var gen_ret = GameFramework.Runtime.Event.EventService.IsPending( _handle );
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
                    
                        var gen_ret = GameFramework.Runtime.Event.EventService.Clear(  );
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
                    GameFramework.Runtime.Event.IEventService _service = (GameFramework.Runtime.Event.IEventService)translator.GetObject(L, 1, typeof(GameFramework.Runtime.Event.IEventService));
                    
                    GameFramework.Runtime.Event.EventService.Initialize( _service );
                    
                    
                    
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
                    
                    GameFramework.Runtime.Event.EventService.Shutdown(  );
                    
                    
                    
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
            
			    LuaAPI.lua_pushboolean(L, GameFramework.Runtime.Event.EventService.IsInitialized);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_SubscriptionCount(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.xlua_pushinteger(L, GameFramework.Runtime.Event.EventService.SubscriptionCount);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_QueuedEventCount(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.xlua_pushinteger(L, GameFramework.Runtime.Event.EventService.QueuedEventCount);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_DelayedEventCount(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.xlua_pushinteger(L, GameFramework.Runtime.Event.EventService.DelayedEventCount);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_ConditionalEventCount(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.xlua_pushinteger(L, GameFramework.Runtime.Event.EventService.ConditionalEventCount);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_TotalDispatched(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.lua_pushint64(L, GameFramework.Runtime.Event.EventService.TotalDispatched);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_LoopRejectCount(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.lua_pushint64(L, GameFramework.Runtime.Event.EventService.LoopRejectCount);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_DeadOwnerRemovalCount(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.lua_pushint64(L, GameFramework.Runtime.Event.EventService.DeadOwnerRemovalCount);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        
        
		
		
		
		
    }
}
