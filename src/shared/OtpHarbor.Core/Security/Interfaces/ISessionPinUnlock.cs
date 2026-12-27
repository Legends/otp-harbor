namespace TOTP.Core.Security.Interfaces;

public interface ISessionPinUnlock : IPlatformQuickUnlock
{
    void ArmAfterFullUnlock(ReadOnlySpan<byte> verifiedVaultKey);
    void ForgetSession();
}
