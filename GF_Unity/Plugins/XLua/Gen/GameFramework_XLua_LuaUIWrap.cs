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
    public class GameFrameworkXLuaLuaUIWrap 
    {
        public static void __Register(RealStatePtr L)
        {
			ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			System.Type type = typeof(GameFramework.XLua.LuaUI);
			Utils.BeginObjectRegister(type, L, translator, 0, 0, 0, 0);
			
			
			
			
			
			
			Utils.EndObjectRegister(type, L, translator, null, null,
			    null, null, null);

		    Utils.BeginClassRegister(type, L, __CreateInstance, 47, 3, 0);
			Utils.RegisterFunc(L, Utils.CLS_IDX, "Install", _m_Install_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Uninstall", _m_Uninstall_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Open", _m_Open_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "OpenAsync", _m_OpenAsync_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Close", _m_Close_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "CloseImmediate", _m_CloseImmediate_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "CloseTop", _m_CloseTop_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "CloseAll", _m_CloseAll_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "IsOpen", _m_IsOpen_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "GetState", _m_GetState_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "GetLayer", _m_GetLayer_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "GetKey", _m_GetKey_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "GetTransform", _m_GetTransform_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "GetGameObject", _m_GetGameObject_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "IsShowing", _m_IsShowing_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "GetController", _m_GetController_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "CloseSelf", _m_CloseSelf_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "CloseSelfImmediate", _m_CloseSelfImmediate_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "DestroyChild", _m_DestroyChild_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "CreateChild", _m_CreateChild_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "FindImage", _m_FindImage_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "FindRawImage", _m_FindRawImage_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "FindText", _m_FindText_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "FindButton", _m_FindButton_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "FindToggle", _m_FindToggle_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "FindSlider", _m_FindSlider_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "FindScrollRect", _m_FindScrollRect_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "FindInput", _m_FindInput_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "FindDropdown", _m_FindDropdown_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "FindCanvasGroup", _m_FindCanvasGroup_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "FindAnimator", _m_FindAnimator_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "FindRect", _m_FindRect_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "FindObject", _m_FindObject_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "FindComponent", _m_FindComponent_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "BindButton", _m_BindButton_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "BindToggle", _m_BindToggle_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "BindSlider", _m_BindSlider_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "BindInput", _m_BindInput_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "BindDropdown", _m_BindDropdown_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "BindScroll", _m_BindScroll_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "BindInputEndEdit", _m_BindInputEndEdit_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "BindPointer", _m_BindPointer_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "SetVisible", _m_SetVisible_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "BindTmpInput", _m_BindTmpInput_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "BindTmpDropdown", _m_BindTmpDropdown_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Subscribe", _m_Subscribe_xlua_st_);
            
			
            
			Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "OpenCount", _g_get_OpenCount);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "CacheCount", _g_get_CacheCount);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "CacheSeconds", _g_get_CacheSeconds);
            
			
			
			Utils.EndClassRegister(type, L, translator);
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int __CreateInstance(RealStatePtr L)
        {
            return LuaAPI.luaL_error(L, "GameFramework.XLua.LuaUI does not have a constructor!");
        }
        
		
        
		
        
        
        
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Install_xlua_st_(RealStatePtr L)
        {
		    try {
            
            
            
                
                {
                    
                    GameFramework.XLua.LuaUI.Install(  );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Uninstall_xlua_st_(RealStatePtr L)
        {
		    try {
            
            
            
                
                {
                    
                    GameFramework.XLua.LuaUI.Uninstall(  );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Open_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 3&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& (LuaAPI.lua_isnil(L, 2) || LuaAPI.lua_type(L, 2) == LuaTypes.LUA_TFUNCTION)&& (LuaAPI.lua_isnil(L, 3) || LuaAPI.lua_type(L, 3) == LuaTypes.LUA_TFUNCTION)) 
                {
                    string _key = LuaAPI.lua_tostring(L, 1);
                    XLua.LuaFunction _onOpened = (XLua.LuaFunction)translator.GetObject(L, 2, typeof(XLua.LuaFunction));
                    XLua.LuaFunction _onFailed = (XLua.LuaFunction)translator.GetObject(L, 3, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.Open( _key, _onOpened, _onFailed );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 2&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& (LuaAPI.lua_isnil(L, 2) || LuaAPI.lua_type(L, 2) == LuaTypes.LUA_TFUNCTION)) 
                {
                    string _key = LuaAPI.lua_tostring(L, 1);
                    XLua.LuaFunction _onOpened = (XLua.LuaFunction)translator.GetObject(L, 2, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.Open( _key, _onOpened );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.XLua.LuaUI.Open!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_OpenAsync_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 3&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& (LuaAPI.lua_isnil(L, 2) || LuaAPI.lua_type(L, 2) == LuaTypes.LUA_TFUNCTION)&& (LuaAPI.lua_isnil(L, 3) || LuaAPI.lua_type(L, 3) == LuaTypes.LUA_TFUNCTION)) 
                {
                    string _key = LuaAPI.lua_tostring(L, 1);
                    XLua.LuaFunction _onOpened = (XLua.LuaFunction)translator.GetObject(L, 2, typeof(XLua.LuaFunction));
                    XLua.LuaFunction _onFailed = (XLua.LuaFunction)translator.GetObject(L, 3, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.OpenAsync( _key, _onOpened, _onFailed );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 2&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& (LuaAPI.lua_isnil(L, 2) || LuaAPI.lua_type(L, 2) == LuaTypes.LUA_TFUNCTION)) 
                {
                    string _key = LuaAPI.lua_tostring(L, 1);
                    XLua.LuaFunction _onOpened = (XLua.LuaFunction)translator.GetObject(L, 2, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.OpenAsync( _key, _onOpened );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.XLua.LuaUI.OpenAsync!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Close_xlua_st_(RealStatePtr L)
        {
		    try {
            
            
            
                
                {
                    string _key = LuaAPI.lua_tostring(L, 1);
                    
                        var gen_ret = GameFramework.XLua.LuaUI.Close( _key );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_CloseImmediate_xlua_st_(RealStatePtr L)
        {
		    try {
            
            
            
                
                {
                    string _key = LuaAPI.lua_tostring(L, 1);
                    
                        var gen_ret = GameFramework.XLua.LuaUI.CloseImmediate( _key );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_CloseTop_xlua_st_(RealStatePtr L)
        {
		    try {
            
            
            
                
                {
                    
                        var gen_ret = GameFramework.XLua.LuaUI.CloseTop(  );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_CloseAll_xlua_st_(RealStatePtr L)
        {
		    try {
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 0) 
                {
                    
                    GameFramework.XLua.LuaUI.CloseAll(  );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 1&& LuaTypes.LUA_TBOOLEAN == LuaAPI.lua_type(L, 1)) 
                {
                    bool _releaseCache = LuaAPI.lua_toboolean(L, 1);
                    
                    GameFramework.XLua.LuaUI.CloseAll( _releaseCache );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.XLua.LuaUI.CloseAll!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_IsOpen_xlua_st_(RealStatePtr L)
        {
		    try {
            
            
            
                
                {
                    string _key = LuaAPI.lua_tostring(L, 1);
                    
                        var gen_ret = GameFramework.XLua.LuaUI.IsOpen( _key );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_GetState_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 1&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)) 
                {
                    string _key = LuaAPI.lua_tostring(L, 1);
                    
                        var gen_ret = GameFramework.XLua.LuaUI.GetState( _key );
                        LuaAPI.xlua_pushinteger(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 1&& translator.Assignable<GameFramework.Unity.UI.UIViewBase>(L, 1)) 
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    
                        var gen_ret = GameFramework.XLua.LuaUI.GetState( _view );
                        LuaAPI.xlua_pushinteger(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.XLua.LuaUI.GetState!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_GetLayer_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    
                        var gen_ret = GameFramework.XLua.LuaUI.GetLayer( _view );
                        LuaAPI.xlua_pushinteger(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_GetKey_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    
                        var gen_ret = GameFramework.XLua.LuaUI.GetKey( _view );
                        LuaAPI.lua_pushstring(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_GetTransform_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    
                        var gen_ret = GameFramework.XLua.LuaUI.GetTransform( _view );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_GetGameObject_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    
                        var gen_ret = GameFramework.XLua.LuaUI.GetGameObject( _view );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_IsShowing_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    
                        var gen_ret = GameFramework.XLua.LuaUI.IsShowing( _view );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_GetController_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    
                        var gen_ret = GameFramework.XLua.LuaUI.GetController( _view );
                        translator.PushAny(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_CloseSelf_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    
                    GameFramework.XLua.LuaUI.CloseSelf( _view );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_CloseSelfImmediate_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    
                    GameFramework.XLua.LuaUI.CloseSelfImmediate( _view );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_DestroyChild_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _owner = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    GameFramework.Unity.UI.UIViewBase _child = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 2, typeof(GameFramework.Unity.UI.UIViewBase));
                    
                    GameFramework.XLua.LuaUI.DestroyChild( _owner, _child );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_CreateChild_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _owner = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _key = LuaAPI.lua_tostring(L, 2);
                    UnityEngine.Transform _parent = (UnityEngine.Transform)translator.GetObject(L, 3, typeof(UnityEngine.Transform));
                    XLua.LuaFunction _onLoaded = (XLua.LuaFunction)translator.GetObject(L, 4, typeof(XLua.LuaFunction));
                    XLua.LuaFunction _onFailed = (XLua.LuaFunction)translator.GetObject(L, 5, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.CreateChild( _owner, _key, _parent, _onLoaded, _onFailed );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_FindImage_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    
                        var gen_ret = GameFramework.XLua.LuaUI.FindImage( _view, _path );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_FindRawImage_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    
                        var gen_ret = GameFramework.XLua.LuaUI.FindRawImage( _view, _path );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_FindText_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    
                        var gen_ret = GameFramework.XLua.LuaUI.FindText( _view, _path );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_FindButton_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    
                        var gen_ret = GameFramework.XLua.LuaUI.FindButton( _view, _path );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_FindToggle_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    
                        var gen_ret = GameFramework.XLua.LuaUI.FindToggle( _view, _path );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_FindSlider_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    
                        var gen_ret = GameFramework.XLua.LuaUI.FindSlider( _view, _path );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_FindScrollRect_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    
                        var gen_ret = GameFramework.XLua.LuaUI.FindScrollRect( _view, _path );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_FindInput_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    
                        var gen_ret = GameFramework.XLua.LuaUI.FindInput( _view, _path );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_FindDropdown_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    
                        var gen_ret = GameFramework.XLua.LuaUI.FindDropdown( _view, _path );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_FindCanvasGroup_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    
                        var gen_ret = GameFramework.XLua.LuaUI.FindCanvasGroup( _view, _path );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_FindAnimator_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    
                        var gen_ret = GameFramework.XLua.LuaUI.FindAnimator( _view, _path );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_FindRect_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    
                        var gen_ret = GameFramework.XLua.LuaUI.FindRect( _view, _path );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_FindObject_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    
                        var gen_ret = GameFramework.XLua.LuaUI.FindObject( _view, _path );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_FindComponent_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    System.Type _type = (System.Type)translator.GetObject(L, 3, typeof(System.Type));
                    
                        var gen_ret = GameFramework.XLua.LuaUI.FindComponent( _view, _path, _type );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_BindButton_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Unity.UI.UIViewBase>(L, 1)&& (LuaAPI.lua_isnil(L, 2) || LuaAPI.lua_type(L, 2) == LuaTypes.LUA_TSTRING)&& (LuaAPI.lua_isnil(L, 3) || LuaAPI.lua_type(L, 3) == LuaTypes.LUA_TFUNCTION)) 
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 3, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.BindButton( _view, _path, _handler );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Unity.UI.UIViewBase>(L, 1)&& translator.Assignable<UnityEngine.UI.Button>(L, 2)&& (LuaAPI.lua_isnil(L, 3) || LuaAPI.lua_type(L, 3) == LuaTypes.LUA_TFUNCTION)) 
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    UnityEngine.UI.Button _button = (UnityEngine.UI.Button)translator.GetObject(L, 2, typeof(UnityEngine.UI.Button));
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 3, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.BindButton( _view, _button, _handler );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.XLua.LuaUI.BindButton!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_BindToggle_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Unity.UI.UIViewBase>(L, 1)&& (LuaAPI.lua_isnil(L, 2) || LuaAPI.lua_type(L, 2) == LuaTypes.LUA_TSTRING)&& (LuaAPI.lua_isnil(L, 3) || LuaAPI.lua_type(L, 3) == LuaTypes.LUA_TFUNCTION)) 
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 3, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.BindToggle( _view, _path, _handler );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Unity.UI.UIViewBase>(L, 1)&& translator.Assignable<UnityEngine.UI.Toggle>(L, 2)&& (LuaAPI.lua_isnil(L, 3) || LuaAPI.lua_type(L, 3) == LuaTypes.LUA_TFUNCTION)) 
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    UnityEngine.UI.Toggle _toggle = (UnityEngine.UI.Toggle)translator.GetObject(L, 2, typeof(UnityEngine.UI.Toggle));
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 3, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.BindToggle( _view, _toggle, _handler );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.XLua.LuaUI.BindToggle!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_BindSlider_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Unity.UI.UIViewBase>(L, 1)&& (LuaAPI.lua_isnil(L, 2) || LuaAPI.lua_type(L, 2) == LuaTypes.LUA_TSTRING)&& (LuaAPI.lua_isnil(L, 3) || LuaAPI.lua_type(L, 3) == LuaTypes.LUA_TFUNCTION)) 
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 3, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.BindSlider( _view, _path, _handler );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Unity.UI.UIViewBase>(L, 1)&& translator.Assignable<UnityEngine.UI.Slider>(L, 2)&& (LuaAPI.lua_isnil(L, 3) || LuaAPI.lua_type(L, 3) == LuaTypes.LUA_TFUNCTION)) 
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    UnityEngine.UI.Slider _slider = (UnityEngine.UI.Slider)translator.GetObject(L, 2, typeof(UnityEngine.UI.Slider));
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 3, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.BindSlider( _view, _slider, _handler );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.XLua.LuaUI.BindSlider!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_BindInput_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Unity.UI.UIViewBase>(L, 1)&& (LuaAPI.lua_isnil(L, 2) || LuaAPI.lua_type(L, 2) == LuaTypes.LUA_TSTRING)&& (LuaAPI.lua_isnil(L, 3) || LuaAPI.lua_type(L, 3) == LuaTypes.LUA_TFUNCTION)) 
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 3, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.BindInput( _view, _path, _handler );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Unity.UI.UIViewBase>(L, 1)&& translator.Assignable<UnityEngine.UI.InputField>(L, 2)&& (LuaAPI.lua_isnil(L, 3) || LuaAPI.lua_type(L, 3) == LuaTypes.LUA_TFUNCTION)) 
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    UnityEngine.UI.InputField _input = (UnityEngine.UI.InputField)translator.GetObject(L, 2, typeof(UnityEngine.UI.InputField));
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 3, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.BindInput( _view, _input, _handler );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.XLua.LuaUI.BindInput!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_BindDropdown_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Unity.UI.UIViewBase>(L, 1)&& (LuaAPI.lua_isnil(L, 2) || LuaAPI.lua_type(L, 2) == LuaTypes.LUA_TSTRING)&& (LuaAPI.lua_isnil(L, 3) || LuaAPI.lua_type(L, 3) == LuaTypes.LUA_TFUNCTION)) 
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 3, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.BindDropdown( _view, _path, _handler );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Unity.UI.UIViewBase>(L, 1)&& translator.Assignable<UnityEngine.UI.Dropdown>(L, 2)&& (LuaAPI.lua_isnil(L, 3) || LuaAPI.lua_type(L, 3) == LuaTypes.LUA_TFUNCTION)) 
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    UnityEngine.UI.Dropdown _dropdown = (UnityEngine.UI.Dropdown)translator.GetObject(L, 2, typeof(UnityEngine.UI.Dropdown));
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 3, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.BindDropdown( _view, _dropdown, _handler );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.XLua.LuaUI.BindDropdown!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_BindScroll_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Unity.UI.UIViewBase>(L, 1)&& (LuaAPI.lua_isnil(L, 2) || LuaAPI.lua_type(L, 2) == LuaTypes.LUA_TSTRING)&& (LuaAPI.lua_isnil(L, 3) || LuaAPI.lua_type(L, 3) == LuaTypes.LUA_TFUNCTION)) 
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 3, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.BindScroll( _view, _path, _handler );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Unity.UI.UIViewBase>(L, 1)&& translator.Assignable<UnityEngine.UI.ScrollRect>(L, 2)&& (LuaAPI.lua_isnil(L, 3) || LuaAPI.lua_type(L, 3) == LuaTypes.LUA_TFUNCTION)) 
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    UnityEngine.UI.ScrollRect _scroll = (UnityEngine.UI.ScrollRect)translator.GetObject(L, 2, typeof(UnityEngine.UI.ScrollRect));
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 3, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.BindScroll( _view, _scroll, _handler );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.XLua.LuaUI.BindScroll!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_BindInputEndEdit_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Unity.UI.UIViewBase>(L, 1)&& (LuaAPI.lua_isnil(L, 2) || LuaAPI.lua_type(L, 2) == LuaTypes.LUA_TSTRING)&& (LuaAPI.lua_isnil(L, 3) || LuaAPI.lua_type(L, 3) == LuaTypes.LUA_TFUNCTION)) 
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 3, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.BindInputEndEdit( _view, _path, _handler );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Unity.UI.UIViewBase>(L, 1)&& translator.Assignable<UnityEngine.UI.InputField>(L, 2)&& (LuaAPI.lua_isnil(L, 3) || LuaAPI.lua_type(L, 3) == LuaTypes.LUA_TFUNCTION)) 
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    UnityEngine.UI.InputField _input = (UnityEngine.UI.InputField)translator.GetObject(L, 2, typeof(UnityEngine.UI.InputField));
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 3, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.BindInputEndEdit( _view, _input, _handler );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.XLua.LuaUI.BindInputEndEdit!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_BindPointer_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 4&& translator.Assignable<GameFramework.Unity.UI.UIViewBase>(L, 1)&& (LuaAPI.lua_isnil(L, 2) || LuaAPI.lua_type(L, 2) == LuaTypes.LUA_TSTRING)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 3)&& (LuaAPI.lua_isnil(L, 4) || LuaAPI.lua_type(L, 4) == LuaTypes.LUA_TFUNCTION)) 
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    int _eventType = LuaAPI.xlua_tointeger(L, 3);
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 4, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.BindPointer( _view, _path, _eventType, _handler );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 4&& translator.Assignable<GameFramework.Unity.UI.UIViewBase>(L, 1)&& translator.Assignable<UnityEngine.Component>(L, 2)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 3)&& (LuaAPI.lua_isnil(L, 4) || LuaAPI.lua_type(L, 4) == LuaTypes.LUA_TFUNCTION)) 
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    UnityEngine.Component _target = (UnityEngine.Component)translator.GetObject(L, 2, typeof(UnityEngine.Component));
                    int _eventType = LuaAPI.xlua_tointeger(L, 3);
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 4, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.BindPointer( _view, _target, _eventType, _handler );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 4&& translator.Assignable<GameFramework.Unity.UI.UIViewBase>(L, 1)&& translator.Assignable<UnityEngine.GameObject>(L, 2)&& LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, 3)&& (LuaAPI.lua_isnil(L, 4) || LuaAPI.lua_type(L, 4) == LuaTypes.LUA_TFUNCTION)) 
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    UnityEngine.GameObject _target = (UnityEngine.GameObject)translator.GetObject(L, 2, typeof(UnityEngine.GameObject));
                    int _eventType = LuaAPI.xlua_tointeger(L, 3);
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 4, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.BindPointer( _view, _target, _eventType, _handler );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.XLua.LuaUI.BindPointer!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_SetVisible_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    bool _visible = LuaAPI.lua_toboolean(L, 2);
                    
                    GameFramework.XLua.LuaUI.SetVisible( _view, _visible );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_BindTmpInput_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Unity.UI.UIViewBase>(L, 1)&& (LuaAPI.lua_isnil(L, 2) || LuaAPI.lua_type(L, 2) == LuaTypes.LUA_TSTRING)&& (LuaAPI.lua_isnil(L, 3) || LuaAPI.lua_type(L, 3) == LuaTypes.LUA_TFUNCTION)) 
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 3, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.BindTmpInput( _view, _path, _handler );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Unity.UI.UIViewBase>(L, 1)&& translator.Assignable<UnityEngine.Component>(L, 2)&& (LuaAPI.lua_isnil(L, 3) || LuaAPI.lua_type(L, 3) == LuaTypes.LUA_TFUNCTION)) 
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    UnityEngine.Component _input = (UnityEngine.Component)translator.GetObject(L, 2, typeof(UnityEngine.Component));
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 3, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.BindTmpInput( _view, _input, _handler );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.XLua.LuaUI.BindTmpInput!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_BindTmpDropdown_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Unity.UI.UIViewBase>(L, 1)&& (LuaAPI.lua_isnil(L, 2) || LuaAPI.lua_type(L, 2) == LuaTypes.LUA_TSTRING)&& (LuaAPI.lua_isnil(L, 3) || LuaAPI.lua_type(L, 3) == LuaTypes.LUA_TFUNCTION)) 
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _path = LuaAPI.lua_tostring(L, 2);
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 3, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.BindTmpDropdown( _view, _path, _handler );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 3&& translator.Assignable<GameFramework.Unity.UI.UIViewBase>(L, 1)&& translator.Assignable<UnityEngine.Component>(L, 2)&& (LuaAPI.lua_isnil(L, 3) || LuaAPI.lua_type(L, 3) == LuaTypes.LUA_TFUNCTION)) 
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    UnityEngine.Component _dropdown = (UnityEngine.Component)translator.GetObject(L, 2, typeof(UnityEngine.Component));
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 3, typeof(XLua.LuaFunction));
                    
                    GameFramework.XLua.LuaUI.BindTmpDropdown( _view, _dropdown, _handler );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.XLua.LuaUI.BindTmpDropdown!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Subscribe_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _view = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _topicName = LuaAPI.lua_tostring(L, 2);
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 3, typeof(XLua.LuaFunction));
                    
                        var gen_ret = GameFramework.XLua.LuaUI.Subscribe( _view, _topicName, _handler );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        
        
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_OpenCount(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.xlua_pushinteger(L, GameFramework.XLua.LuaUI.OpenCount);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_CacheCount(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.xlua_pushinteger(L, GameFramework.XLua.LuaUI.CacheCount);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_CacheSeconds(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.lua_pushnumber(L, GameFramework.XLua.LuaUI.CacheSeconds);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        
        
		
		
		
		
    }
}
