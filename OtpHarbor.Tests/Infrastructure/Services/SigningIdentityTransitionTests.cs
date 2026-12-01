using System.Text;
using NSec.Cryptography;
using TOTP.Core.Services.Interfaces;
using TOTP.Infrastructure.Services;

namespace TOTP.Tests.Infrastructure.Services;

public sealed class SigningIdentityTransitionTests
{
    [Theory]
    [InlineData("stable")]
    [InlineData("rc")]
    public void RetainedOriginalFeedOffersBridgeAfterLaterRelease(string legacyChannel)
    {
        using var original = Key.Create(SignatureAlgorithm.Ed25519);
        using var replacement = Key.Create(SignatureAlgorithm.Ed25519);
        var oldPin = Convert.ToBase64String(original.PublicKey.Export(KeyBlobFormat.RawPublicKey));
        var newPin = Convert.ToBase64String(replacement.PublicKey.Export(KeyBlobFormat.RawPublicKey));
        var legacyVersion = new Version(3, 0, 5, legacyChannel == "rc" ? 1 : 65535);
        var bridgeVersion = new Version(3, 0, 6, 65535);
        var nextVersion = new Version(3, 0, 7, 65535);
        var bridgePayload = "synthetic bridge package"u8.ToArray();
        var nextPayload = "synthetic later package"u8.ToArray();
        var originalFeed = CreateSignedFeed(original, bridgeVersion, bridgePayload);
        var replacementFeed = CreateSignedFeed(replacement, nextVersion, nextPayload);
        var appcastVerifier = new SignedAppcastVerifier();
        var payloadVerifier = new SignedPayloadVerifier();
        var legacyRequest = new SignedAppcastCheckRequest(
            originalFeed.Bytes, originalFeed.Signature, oldPin, legacyVersion,
            "linux", "x64", true, Channel: legacyChannel);
        var bridgeOffer = appcastVerifier.Verify(legacyRequest);

        Assert.Equal(SignedAppcastCheckStatus.UpdateAvailable, bridgeOffer.Status);
        Assert.Equal(bridgeVersion, bridgeOffer.Version);
        Assert.Equal("https://example.invalid/releases/download/v3.0.6/OTP-Harbor-linux-x64-3.0.6.tar.gz",
            bridgeOffer.ArtifactUri?.AbsoluteUri);
        Assert.True(payloadVerifier.Verify(bridgePayload, bridgeOffer.ArtifactSignature!, oldPin));
        Assert.Equal(SignedAppcastCheckStatus.NoApplicableUpdate,
            appcastVerifier.Verify(legacyRequest with { CurrentVersion = bridgeVersion }).Status);

        var nextRequest = new SignedAppcastCheckRequest(
            replacementFeed.Bytes, replacementFeed.Signature, newPin, bridgeVersion, "linux", "x64", true);
        var nextOffer = appcastVerifier.Verify(nextRequest);
        Assert.Equal(SignedAppcastCheckStatus.UpdateAvailable, nextOffer.Status);
        Assert.Equal(nextVersion, nextOffer.Version);
        Assert.True(payloadVerifier.Verify(nextPayload, nextOffer.ArtifactSignature!, newPin));
        Assert.Equal(SignedAppcastCheckStatus.InvalidSignature,
            appcastVerifier.Verify(nextRequest with { PublicKey = oldPin }).Status);
        Assert.Equal(SignedAppcastCheckStatus.InvalidSignature,
            appcastVerifier.Verify(legacyRequest with { PublicKey = newPin }).Status);
    }

    [Fact]
    public void IndependentIdentitiesAuthenticateOnlyTheirOwnFeedAndPayload()
    {
        using var original = Key.Create(SignatureAlgorithm.Ed25519);
        using var replacement = Key.Create(SignatureAlgorithm.Ed25519);
        var originalPublic = Convert.ToBase64String(original.PublicKey.Export(KeyBlobFormat.RawPublicKey));
        var replacementPublic = Convert.ToBase64String(replacement.PublicKey.Export(KeyBlobFormat.RawPublicKey));
        var payload = "synthetic transition payload"u8.ToArray();
        var tampered = "modified transition payload"u8.ToArray();
        var originalSignature = Convert.ToBase64String(SignatureAlgorithm.Ed25519.Sign(original, payload));
        var replacementSignature = Convert.ToBase64String(SignatureAlgorithm.Ed25519.Sign(replacement, payload));
        var verifier = new SignedPayloadVerifier();
        Assert.True(verifier.Verify(payload, originalSignature, originalPublic));
        Assert.True(verifier.Verify(payload, replacementSignature, replacementPublic));
        Assert.False(verifier.Verify(payload, originalSignature, replacementPublic));
        Assert.False(verifier.Verify(payload, replacementSignature, originalPublic));
        Assert.False(verifier.Verify(tampered, originalSignature, originalPublic));
        Assert.False(verifier.Verify(tampered, replacementSignature, replacementPublic));

        var appcastVerifier = new SignedAppcastVerifier();
        foreach (var (key, pin, otherPin) in new[]
        {
            (original, originalPublic, replacementPublic),
            (replacement, replacementPublic, originalPublic)
        })
        {
            var (feed, signature) = CreateSignedFeed(key, new Version(99, 0, 0, 65535), payload);
            var request = new SignedAppcastCheckRequest(feed, signature, pin, new Version(1, 0, 0), "linux", "x64", true);
            Assert.Equal(SignedAppcastCheckStatus.UpdateAvailable, appcastVerifier.Verify(request).Status);
            Assert.Equal(SignedAppcastCheckStatus.InvalidSignature, appcastVerifier.Verify(request with { PublicKey = otherPin }).Status);
            Assert.Equal(SignedAppcastCheckStatus.InvalidSignature, appcastVerifier.Verify(request with { AppcastBytes = feed.Concat(" "u8.ToArray()).ToArray() }).Status);
        }
    }

    private static (byte[] Bytes, string Signature) CreateSignedFeed(Key key, Version version, byte[] payload)
    {
        var payloadSignature = Convert.ToBase64String(SignatureAlgorithm.Ed25519.Sign(key, payload));
        var release = version.ToString(3);
        var bytes = Encoding.UTF8.GetBytes($"""
            <rss version="2.0" xmlns:sparkle="http://www.andymatuschak.org/xml-namespaces/sparkle">
              <channel><item>
                <enclosure url="https://example.invalid/releases/download/v{release}/OTP-Harbor-linux-x64-{release}.tar.gz"
                    sparkle:version="{version}" sparkle:shortVersionString="{release}" sparkle:channel="stable"
                    sparkle:os="linux" sparkle:architecture="x64" sparkle:edSignature="{payloadSignature}" />
              </item></channel>
            </rss>
            """);
        return (bytes, Convert.ToBase64String(SignatureAlgorithm.Ed25519.Sign(key, bytes)));
    }
}
