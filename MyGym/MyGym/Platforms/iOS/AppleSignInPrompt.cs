using AuthenticationServices;
using Foundation;
using MyGym.Core;
using UIKit;

namespace MyGym.Platforms.iOS;

internal static class AppleSignInPrompt
{
    internal static async Task<AppleAuthorization?> AuthenticateAsync(string state, string nonce)
    {
        var window = Platform.GetCurrentUIViewController()?.View?.Window ??
            throw new GymException(ErrorCode.Unavailable, "ProviderUnavailable");
        using var provider = new ASAuthorizationAppleIdProvider();
        using var request = provider.CreateRequest();
        request.RequestedScopes = [ASAuthorizationScope.FullName, ASAuthorizationScope.Email];
        request.State = state;
        request.Nonce = nonce;

        using var callback = new PromptDelegate(window, state);
        using var controller = new ASAuthorizationController([request]) { Delegate = callback, PresentationContextProvider = callback };
        controller.PerformRequests();
        return await callback.Completion.Task;
    }

    private sealed class PromptDelegate(UIWindow window, string state)
        : ASAuthorizationControllerDelegate, IASAuthorizationControllerPresentationContextProviding
    {
        internal TaskCompletionSource<AppleAuthorization?> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public UIWindow GetPresentationAnchor(ASAuthorizationController controller) => window;

        public override void DidComplete(ASAuthorizationController controller, ASAuthorization authorization)
        {
            if (authorization.GetCredential<ASAuthorizationAppleIdCredential>() is not { } credential || credential.State != state ||
                credential.AuthorizationCode?.ToString(NSStringEncoding.UTF8) is not { Length: > 0 } code ||
                credential.IdentityToken?.ToString(NSStringEncoding.UTF8) is not { Length: > 0 } token)
            {
                Completion.TrySetException(new GymException(ErrorCode.Unauthorized, "ProviderAuthorizationFailed"));
                return;
            }

            var name = credential.FullName is { } parts ? $"{parts.GivenName} {parts.FamilyName}".Trim() : null;
            Completion.TrySetResult(new(state, code, token, name));
        }

        public override void DidComplete(ASAuthorizationController controller, NSError error)
        {
            if (error.Domain == ASAuthorizationError.Canceled.GetDomain()?.ToString() &&
                error.Code == (long)ASAuthorizationError.Canceled)
                Completion.TrySetResult(null);
            else
                Completion.TrySetException(new GymException(ErrorCode.Unavailable, "ProviderUnavailable"));
        }
    }
}
