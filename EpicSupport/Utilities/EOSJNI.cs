using MelonLoader.Java;

using LabFusion.Data;

using System.Runtime.InteropServices;

namespace MarrowFusion.Epic;

public static class EOSJNI
{
    public static bool IsInitialized { get; private set; } = false;

    private static JClass eosSdkClass;
    private static JClass unityPlayerClass;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int JNI_OnLoadDelegate(IntPtr javaVM, IntPtr reserved);

    public static string GetDexRelativePath() => EpicResourcePaths.DexRelativePath;

    public static string GetDexAbsolutePath() => ExternalResources.GetAbsolutePath(GetDexRelativePath());

    public static bool TryGetDexAbsolutePath(out string absolutePath)
    {
        absolutePath = null;

        if (!ExternalResources.IsAvailable)
        {
            return false;
        }

        absolutePath = GetDexAbsolutePath();
        return Directory.Exists(absolutePath);
    }

    public static bool IsDexAvailable()
    {
        if (IsInitialized)
        {
            return true;
        }

        return TryGetDexAbsolutePath(out _);
    }

    public static bool TryInitialize()
    {
        Initialize();
        return IsInitialized;
    }

    public static void Initialize()
    {
        if (IsInitialized)
        {
            return;
        }

        try
        {
            if (!TryGetDexAbsolutePath(out var path))
            {
                return;
            }

            foreach (string dexFile in Directory.GetFiles(path, "*.dex", SearchOption.TopDirectoryOnly))
            {
                InjectDex(dexFile);
            }

            unityPlayerClass = JNI.FindClass("com/unity3d/player/UnityPlayer");
            eosSdkClass = JNI.FindClass("com/epicgames/mobile/eossdk/EOSSDK");

            InvokeJNIOnLoad();
            LoadNativeLibrary();
            InitializeEOS();
            
            IsInitialized = true;
        }
        catch (Exception e)
        {
            EpicModule.Logger.LogException("EOS JNI Initialization", e);
            IsInitialized = false;
        }
    }
    
    private static void InjectDex(string dexPath)
    {
        JClass threadClass = JNI.FindClass("java/lang/Thread");

        JMethodID currentThreadMethod = threadClass.GetStaticMethodID("currentThread", "()Ljava/lang/Thread;");

        JObject currentThread = JNI.CallStaticObjectMethod<JObject>(threadClass, currentThreadMethod);

        JMethodID getContextClassLoaderMethod = threadClass.GetMethodID("getContextClassLoader", "()Ljava/lang/ClassLoader;");

        JObject classLoader = JNI.CallObjectMethod<JObject>(currentThread, getContextClassLoaderMethod);

        JObject dexPathString = JNI.NewString(dexPath);

        JClass baseDexClassLoaderClass = JNI.FindClass("dalvik/system/BaseDexClassLoader");

        JFieldID pathListField = baseDexClassLoaderClass.GetFieldID("pathList", "Ldalvik/system/DexPathList;");

        JObject pathList = JNI.GetObjectField<JObject>(classLoader, pathListField);

        JClass dexPathListClass = JNI.FindClass("dalvik/system/DexPathList");

        JMethodID addDexPathMethod = dexPathListClass.GetMethodID("addDexPath", "(Ljava/lang/String;Ljava/io/File;)V");
        
        JNI.CallVoidMethod(pathList, addDexPathMethod, new JValue(dexPathString), new JValue(IntPtr.Zero));

        JNI.CheckExceptionAndThrow();
    }

    private static void InvokeJNIOnLoad()
    {
        IntPtr onLoadPtr = MelonLoader.NativeLibrary.GetExport(EOSSDKLoader.LibraryPtr, "JNI_OnLoad");

        var onLoad = Marshal.GetDelegateForFunctionPointer<JNI_OnLoadDelegate>(onLoadPtr);

        int result = onLoad(JNI.JavaVMPtr, IntPtr.Zero);
    }

    private static void LoadNativeLibrary()
    {
        JFieldID activityField = JNI.GetStaticFieldID(unityPlayerClass, "currentActivity", "Landroid/app/Activity;");

        JObject activity = JNI.GetStaticObjectField<JObject>(unityPlayerClass, activityField);

        JClass contextClass = JNI.FindClass("android/content/Context");

        JMethodID getPackageNameMethod = JNI.GetMethodID(contextClass, "getPackageName", "()Ljava/lang/String;");

        JString packageNameObject = JNI.CallObjectMethod<JString>(activity, getPackageNameMethod);
        
        string libraryPath = $"/data/data/{packageNameObject.GetString()}/libEOSSDK.so";

        JClass systemClass = JNI.FindClass("java/lang/System");

        JMethodID loadMethod = JNI.GetStaticMethodID(systemClass, "load", "(Ljava/lang/String;)V");

        JNI.CallStaticVoidMethod(systemClass, loadMethod, JNI.NewString(libraryPath));
    }

    private static void InitializeEOS()
    {
        JFieldID activityField = JNI.GetStaticFieldID(unityPlayerClass, "currentActivity", "Landroid/app/Activity;");

        JObject activity = JNI.GetStaticObjectField<JObject>(unityPlayerClass, activityField);

        JMethodID initMethod = eosSdkClass.GetStaticMethodID("init", "(Landroid/app/Activity;)V");

        JNI.CallStaticVoidMethod(eosSdkClass, initMethod, activity);
    }
}