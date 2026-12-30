using MelonLoader.Java;

using LabFusion.Data;

using System.Runtime.InteropServices;
using MelonLoader.Utils;

namespace MarrowFusion.Epic;

public static class EOSJNI
{
    public static bool IsInitialized { get; private set; } = false;

    private static JClass unityPlayerClass;
    private static JClass eosSdkClass;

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
            
            if (unityPlayerClass == null || eosSdkClass == null)
            {
                EpicModule.Logger.Error("Failed to find required Java classes for EOS SDK initialization.");
                return;
            }

            InvokeJNIOnLoad(EOSSDKLoader.LibraryPtr);
            LoadJavaNativeLibrary(Path.GetFileName(EOSSDKLoader.GetSDKAbsolutePath()));
            InitializeEOS();
            
            IsInitialized = true;
        }
        catch (Exception e)
        {
            EpicModule.Logger.LogException("EOS JNI Initialization", e);
            IsInitialized = false;

            if (e is JThrowableException throwableException)
            {
                throwableException.Throwable?.Dispose();
            }
        }
    }
    
    private static void InjectDex(string dexPath)
    {
        JClass threadClass = JNI.FindClass("java/lang/Thread");

        JMethodID currentThreadMethod = threadClass.GetStaticMethodID("currentThread", "()Ljava/lang/Thread;");

        using JObject currentThread = JNI.CallStaticObjectMethod<JObject>(threadClass, currentThreadMethod);

        JMethodID getContextClassLoaderMethod = threadClass.GetMethodID("getContextClassLoader", "()Ljava/lang/ClassLoader;");

        using JObject classLoader = JNI.CallObjectMethod<JObject>(currentThread, getContextClassLoaderMethod);

        using JString dexPathString = JNI.NewString(dexPath);

        JClass baseDexClassLoaderClass = JNI.FindClass("dalvik/system/BaseDexClassLoader");

        JFieldID pathListField = baseDexClassLoaderClass.GetFieldID("pathList", "Ldalvik/system/DexPathList;");

        using JObject pathList = JNI.GetObjectField<JObject>(classLoader, pathListField);

        JClass dexPathListClass = JNI.FindClass("dalvik/system/DexPathList");

        JMethodID addDexPathMethod = dexPathListClass.GetMethodID("addDexPath", "(Ljava/lang/String;Ljava/io/File;)V");
        
        JNI.CallVoidMethod(pathList, addDexPathMethod, new JValue(dexPathString), new JValue(IntPtr.Zero));

        JNI.CheckExceptionAndThrow();
    }
    
    // must be called after a call to MelonLoader.NativeLibrary.LoadLib as LoadLib will copy the library to the correct location
    private static void LoadJavaNativeLibrary(string libraryName)
    {
        string libraryPath = $"/data/data/{MelonEnvironment.PackageName}/{libraryName}";

        JClass systemClass = JNI.FindClass("java/lang/System");

        JMethodID loadMethod = JNI.GetStaticMethodID(systemClass, "load", "(Ljava/lang/String;)V");

        using JString libraryPathString = JNI.NewString(libraryPath);

        JNI.CallStaticVoidMethod(systemClass, loadMethod, new JValue(libraryPathString));
    }
    
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int JNI_OnLoadDelegate(IntPtr javaVM, IntPtr reserved);
    
    private static void InvokeJNIOnLoad(IntPtr libraryPtr)
    {
        IntPtr onLoadPtr = MelonLoader.NativeLibrary.GetExport(libraryPtr, "JNI_OnLoad");

        var onLoad = Marshal.GetDelegateForFunctionPointer<JNI_OnLoadDelegate>(onLoadPtr);

        int result = onLoad(JNI.JavaVMPtr, IntPtr.Zero);
    }

    private static void InitializeEOS()
    {
        JFieldID activityField = JNI.GetStaticFieldID(unityPlayerClass, "currentActivity", "Landroid/app/Activity;");

        using JObject activity = JNI.GetStaticObjectField<JObject>(unityPlayerClass, activityField);

        JMethodID initMethod = eosSdkClass.GetStaticMethodID("init", "(Landroid/app/Activity;)V");

        JNI.CallStaticVoidMethod(eosSdkClass, initMethod, activity);
    }
}