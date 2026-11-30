using System.Text;
using NSec.Cryptography;
using TOTP.Core.Services.Interfaces;
using TOTP.Infrastructure.Services;

namespace TOTP.Tests.Infrastructure.Services;

public sealed class SigningIdentityTransitionTests
{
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
        foreach (var (key, pin, otherPin, payloadSignature) in new[]
        {
            (original, originalPublic, replacementPublic, originalSignature),
            (replacement, replacementPublic, originalPublic, replacementSignature)
        })
        {
            var feed = Encoding.UTF8.GetBytes($"""
                <rss version="2.0" xmlns:sparkle="http://www.andymatuschak.org/xml-namespaces/sparkle">
                  <channel><item><sparkle:version>99.0.0</sparkle:version>
                    <sparkle:os>linux</sparkle:os><sparkle:architecture>x64</sparkle:architecture>
                    <enclosure url="https://example.invalid/update.tar.gz" sparkle:edSignature="{payloadSignature}" />
                  </item></channel>
                </rss>
                """);
            var signature = Convert.ToBase64String(SignatureAlgorithm.Ed25519.Sign(key, feed));
            var request = new SignedAppcastCheckRequest(feed, signature, pin, new Version(1, 0, 0), "linux", "x64", true);
            Assert.Equal(SignedAppcastCheckStatus.UpdateAvailable, appcastVerifier.Verify(request).Status);
            Assert.Equal(SignedAppcastCheckStatus.InvalidSignature, appcastVerifier.Verify(request with { PublicKey = otherPin }).Status);
            Assert.Equal(SignedAppcastCheckStatus.InvalidSignature, appcastVerifier.Verify(request with { AppcastBytes = feed.Concat(" "u8.ToArray()).ToArray() }).Status);
        }
    }
}
