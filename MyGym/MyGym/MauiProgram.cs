using Microsoft.Extensions.Logging;
using System.Globalization;
using System.Reflection;
using MyGym.Core;
using MyGym.Infrastructure;
using MyGym.Infrastructure.Content;
using MyGym.Infrastructure.Rest;
using MyGym.Presentation;
using Sharpnado.MaterialFrame;

namespace MyGym;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>().UseSharpnadoMaterialFrame(loggerEnable: false)
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSans");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansStrong");
                fonts.AddFont("NotoSans-Regular.ttf", "Body");
                fonts.AddFont("Montserrat-Bold.ttf", "Strong");
                fonts.AddFont("Anton.ttf", "Brand");
            });
#if IOS
        builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<Shell, Platforms.iOS.MyGymShellRenderer>());
#endif
        TapFeedback.Register();
        Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("MyGymField", (handler, view) =>
        {
#if ANDROID
            handler.PlatformView.BackgroundTintList = Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent);
#endif
        });
        Microsoft.Maui.Handlers.EditorHandler.Mapper.AppendToMapping("MyGymField", (handler, view) =>
        {
#if ANDROID
            handler.PlatformView.BackgroundTintList = Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent);
#endif
        });
        Microsoft.Maui.Handlers.PickerHandler.Mapper.AppendToMapping("MyGymField", (handler, view) =>
        {
#if ANDROID
            handler.PlatformView.BackgroundTintList = Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent);
#endif
        });
        Microsoft.Maui.Handlers.SearchBarHandler.Mapper.AppendToMapping("MyGymSearch", (handler, view) =>
        {
#if ANDROID
            var plate = handler.PlatformView.FindViewById(Resource.Id.search_plate);
            plate?.SetBackgroundColor(Android.Graphics.Color.Transparent);
#endif
        });
#if MYGYM_LOCAL_API
        var mode = DataMode.LocalApi;
#elif MYGYM_REST
        var mode = DataMode.Rest;
#else
        var mode = DataMode.DemoLocal;
#endif
        var metadata = typeof(MauiProgram).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>();
        string? BuildSetting(string key) => metadata.FirstOrDefault(attribute => attribute.Key == key)?.Value;

        DateTimeOffset? previewNow = null;
#if MYGYM_LOCAL_API && DEBUG
        if (DateTimeOffset.TryParse(BuildSetting("MyGymPreviewNow"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var simulatedTime))
            previewNow = simulatedTime;
#endif
        builder.Services.AddSingleton(new AppMode(mode, previewNow));
        builder.Services.AddSingleton<ITokenStore>(new SecureTokenStore(mode));
        builder.Services.AddSingleton<IAppIconService, PlatformIconService>();
        var endpointSetting = BuildSetting("MyGymApiEndpoint");
        var endpoint = Uri.TryCreate(endpointSetting?.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var address) &&
            ApiClient.SupportsEndpoint(address, allowLoopbackHttp: mode == DataMode.LocalApi) ? address : null;
        builder.Services.AddMyGymData(new(mode, FileSystem.AppDataDirectory, endpoint));
        builder.Services.AddSingleton<IExerciseMediaService>(new ExerciseMediaService(
            Path.Combine(FileSystem.CacheDirectory, "mygym-exercise-media"), FileSystem.OpenAppPackageFileAsync));
        builder.Services.AddSingleton<AppFlow>();
        builder.Services.AddSingleton<SocialSignInCoordinator>();
        builder.Services.AddSingleton<ThemeManager>();
#if DEBUG
        builder.Logging.AddDebug();
#endif
        return builder.Build();
    }
}

