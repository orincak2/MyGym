using MyGym.Core;

namespace MyGym.Presentation;

internal sealed class ExerciseMediaView : ContentView
{
    private readonly Image _image;
    private readonly IDispatcher _dispatcher;

    public ExerciseMediaView(ExerciseMedia media)
    {
        _dispatcher = Dispatcher;
        _image = new Image
        {
            Source = ImageSource.FromFile(media.LocalFile), HeightRequest = 180,
            Aspect = Aspect.AspectFit, IsAnimationPlaying = false
        };
        SemanticProperties.SetDescription(_image, Texts.Get("Instructions"));
        Content = Ui.Stack(_image, Ui.Label(media.Attribution, 12, muted: true));
        Loaded += (_, _) => SetPlaying(true);
        Unloaded += (_, _) => SetPlaying(false);
    }

    internal void SetPlaying(bool value)
    {
        if (_dispatcher.IsDispatchRequired)
            _dispatcher.Dispatch(() => _image.IsAnimationPlaying = value);
        else
            _image.IsAnimationPlaying = value;
    }
}
