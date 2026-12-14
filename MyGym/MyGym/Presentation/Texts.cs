using System.Globalization;
using System.Resources;
using MyGym.Core;

namespace MyGym.Presentation;

public static class Texts
{
    private static readonly ResourceManager Strings = new("MyGym.Resources.Strings", typeof(Texts).Assembly);
    public static readonly CultureInfo Slovak = CultureInfo.GetCultureInfo("sk-SK");

    public static string Get(string key) => Strings.GetString(key, Slovak) ?? key;

    public static string Error(Exception error) => error is GymException gym
        ? Strings.GetString(gym.MessageKey, Slovak) ?? Get(gym.Code.ToString())
        : Get("Unexpected");
}
