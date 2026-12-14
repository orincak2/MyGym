#if MYGYM_REST
using Android.App;
using Android.Content;
using Android.Content.PM;
using Microsoft.Maui.Authentication;
using MyGym.Core;

namespace MyGym.Platforms.Android;

[Activity(NoHistory = true, LaunchMode = LaunchMode.SingleTop, Exported = true)]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable },
    DataScheme = SocialSignInProof.CallbackScheme, DataHost = "callback")]
public sealed class SocialSignInCallbackActivity : WebAuthenticatorCallbackActivity;
#endif
