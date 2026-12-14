using Android.App;
using Android.Content;
using Android.OS;

namespace MyGym;

// Launcher aliases must never be the root of the MAUI task. Android removes
// tasks whose root component is disabled even when DontKillApp is specified.
[Activity(Name = "com.companyname.mygym.LauncherActivity", Exported = false,
    NoHistory = true, ExcludeFromRecents = true, TaskAffinity = "com.companyname.mygym.launcher",
    Theme = "@android:style/Theme.NoDisplay")]
public sealed class LauncherActivity : Activity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        var intent = new Intent(this, typeof(MainActivity));
        intent.AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);
        StartActivity(intent);
        Finish();
    }
}
