using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Mindweave.Application.Credentials;

namespace Mindweave.Infrastructure.Credentials;

/// <summary>
/// Generic-password items in the user's login keychain via Security.framework (SecItem API).
/// Service name is per channel, so tracks and builds never share secrets; the account is the reference. Listing asks for
/// attributes only, never data, so it raises no prompt (D2 §2.3).
/// </summary>
[SupportedOSPlatform("macos")]
internal sealed partial class MacKeychainCredentialStore(string service) : ICredentialStore
{
    private const int ErrSecSuccess = 0;
    private const int ErrSecItemNotFound = -25300;
    private const int ErrSecDuplicateItem = -25299;

    private const string SecurityPath = "/System/Library/Frameworks/Security.framework/Security";
    private const string CoreFoundationPath = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const uint KCFStringEncodingUTF8 = 0x08000100;

    private static readonly Lazy<Constants> Keys = new(Constants.Load);

    /// <summary>The origin of a CFDate (CFAbsoluteTime counts seconds from it).</summary>
    private static readonly DateTimeOffset ReferenceDate = new(2001, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public Task<string?> ReadAsync(string reference, CancellationToken cancellationToken) =>
        Task.Run(() => Read(reference), cancellationToken);

    public Task WriteAsync(string reference, string secret, CancellationToken cancellationToken) =>
        Task.Run(() => Write(reference, secret), cancellationToken);

    public Task DeleteAsync(string reference, CancellationToken cancellationToken) =>
        Task.Run(() => Delete(reference), cancellationToken);

    public Task<IReadOnlyList<StoredCredential>> ListAsync(CancellationToken cancellationToken) =>
        Task.Run(List, cancellationToken);

    private string? Read(string reference)
    {
        var k = Keys.Value;
        using var scope = new CfScope();
        var query = scope.Dictionary(
            (k.Class, k.ClassGenericPassword),
            (k.AttrService, scope.String(service)),
            (k.AttrAccount, scope.String(reference)),
            (k.ReturnData, k.True),
            (k.MatchLimit, k.MatchLimitOne));
        var status = SecItemCopyMatching(query, out var data);
        if (status == ErrSecItemNotFound)
        {
            return null;
        }

        Check(status, "read");
        try
        {
            var length = (int)CFDataGetLength(data);
            var bytes = new byte[length];
            Marshal.Copy(CFDataGetBytePtr(data), bytes, 0, length);
            return Encoding.UTF8.GetString(bytes);
        }
        finally
        {
            CFRelease(data);
        }
    }

    private void Write(string reference, string secret)
    {
        var k = Keys.Value;
        using var scope = new CfScope();
        var value = scope.Data(Encoding.UTF8.GetBytes(secret));
        var item = scope.Dictionary(
            (k.Class, k.ClassGenericPassword),
            (k.AttrService, scope.String(service)),
            (k.AttrAccount, scope.String(reference)),
            (k.AttrLabel, scope.String($"{service} ({reference})")),
            (k.ValueData, value));
        var status = SecItemAdd(item, IntPtr.Zero);
        if (status == ErrSecDuplicateItem)
        {
            var query = scope.Dictionary(
                (k.Class, k.ClassGenericPassword),
                (k.AttrService, scope.String(service)),
                (k.AttrAccount, scope.String(reference)));
            status = SecItemUpdate(query, scope.Dictionary((k.ValueData, value)));
        }

        Check(status, "write");
    }

    private void Delete(string reference)
    {
        var k = Keys.Value;
        using var scope = new CfScope();
        var status = SecItemDelete(scope.Dictionary(
            (k.Class, k.ClassGenericPassword),
            (k.AttrService, scope.String(service)),
            (k.AttrAccount, scope.String(reference))));
        if (status != ErrSecItemNotFound)
        {
            Check(status, "delete");
        }
    }

    private IReadOnlyList<StoredCredential> List()
    {
        var k = Keys.Value;
        using var scope = new CfScope();
        var query = scope.Dictionary(
            (k.Class, k.ClassGenericPassword),
            (k.AttrService, scope.String(service)),
            (k.ReturnAttributes, k.True),
            (k.MatchLimit, k.MatchLimitAll));
        var status = SecItemCopyMatching(query, out var result);
        if (status == ErrSecItemNotFound)
        {
            return [];
        }

        Check(status, "list");
        try
        {
            // With kSecMatchLimitAll the result is an array of attribute dictionaries; a dictionary alone is taken as one.
            var type = CFGetTypeID(result);
            if (type == CFDictionaryGetTypeID())
            {
                return Item(result) is { } one ? [one] : [];
            }

            if (type != CFArrayGetTypeID())
            {
                throw new CredentialUnavailableException("Keychain list returned an unexpected result.");
            }

            var items = new List<StoredCredential>();
            var count = CFArrayGetCount(result);
            for (nint i = 0; i < count; i++)
            {
                if (Item(CFArrayGetValueAtIndex(result, i)) is { } item)
                {
                    items.Add(item);
                }
            }

            return items;
        }
        finally
        {
            CFRelease(result);
        }

        StoredCredential? Item(IntPtr attributes)
        {
            if (attributes == IntPtr.Zero || CFGetTypeID(attributes) != CFDictionaryGetTypeID())
            {
                return null;
            }

            var account = CFDictionaryGetValue(attributes, k.AttrAccount);
            if (account == IntPtr.Zero || CFGetTypeID(account) != CFStringGetTypeID())
            {
                return null;
            }

            var modified = CFDictionaryGetValue(attributes, k.AttrModificationDate);
            DateTimeOffset? at = modified != IntPtr.Zero && CFGetTypeID(modified) == CFDateGetTypeID()
                ? ReferenceDate.AddSeconds(CFDateGetAbsoluteTime(modified))
                : null;
            return new StoredCredential(Text(account), at);
        }
    }

    /// <summary>A CFString as managed text.</summary>
    private static string Text(IntPtr cfString)
    {
        var size = CFStringGetMaximumSizeForEncoding(CFStringGetLength(cfString), KCFStringEncodingUTF8) + 1;
        var buffer = new byte[size];
        if (!CFStringGetCString(cfString, buffer, size, KCFStringEncodingUTF8))
        {
            throw new CredentialUnavailableException("Keychain list returned an unreadable account.");
        }

        return Encoding.UTF8.GetString(buffer, 0, Array.IndexOf(buffer, (byte)0) is var end and >= 0 ? end : buffer.Length);
    }

    private static void Check(int status, string operation)
    {
        if (status != ErrSecSuccess)
        {
            // Locked keychain, denied access or a missing keychain all mean: unavailable, never a plain-text fallback.
            throw new CredentialUnavailableException($"Keychain {operation} failed (OSStatus {status}).");
        }
    }

    [LibraryImport(SecurityPath)]
    private static partial int SecItemCopyMatching(IntPtr query, out IntPtr result);

    [LibraryImport(SecurityPath)]
    private static partial int SecItemAdd(IntPtr attributes, IntPtr result);

    [LibraryImport(SecurityPath)]
    private static partial int SecItemUpdate(IntPtr query, IntPtr attributesToUpdate);

    [LibraryImport(SecurityPath)]
    private static partial int SecItemDelete(IntPtr query);

    [LibraryImport(CoreFoundationPath)]
    private static partial void CFRelease(IntPtr cf);

    [LibraryImport(CoreFoundationPath, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr CFStringCreateWithCString(IntPtr allocator, string text, uint encoding);

    [LibraryImport(CoreFoundationPath)]
    private static partial IntPtr CFDataCreate(IntPtr allocator, byte[] bytes, nint length);

    [LibraryImport(CoreFoundationPath)]
    private static partial nint CFDataGetLength(IntPtr data);

    [LibraryImport(CoreFoundationPath)]
    private static partial IntPtr CFDataGetBytePtr(IntPtr data);

    [LibraryImport(CoreFoundationPath)]
    private static partial nuint CFGetTypeID(IntPtr cf);

    [LibraryImport(CoreFoundationPath)]
    private static partial nuint CFArrayGetTypeID();

    [LibraryImport(CoreFoundationPath)]
    private static partial nuint CFDictionaryGetTypeID();

    [LibraryImport(CoreFoundationPath)]
    private static partial nuint CFStringGetTypeID();

    [LibraryImport(CoreFoundationPath)]
    private static partial nuint CFDateGetTypeID();

    [LibraryImport(CoreFoundationPath)]
    private static partial nint CFArrayGetCount(IntPtr array);

    [LibraryImport(CoreFoundationPath)]
    private static partial IntPtr CFArrayGetValueAtIndex(IntPtr array, nint index);

    [LibraryImport(CoreFoundationPath)]
    private static partial IntPtr CFDictionaryGetValue(IntPtr dictionary, IntPtr key);

    [LibraryImport(CoreFoundationPath)]
    private static partial nint CFStringGetLength(IntPtr text);

    [LibraryImport(CoreFoundationPath)]
    private static partial nint CFStringGetMaximumSizeForEncoding(nint length, uint encoding);

    [LibraryImport(CoreFoundationPath)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool CFStringGetCString(IntPtr text, [Out] byte[] buffer, nint bufferSize, uint encoding);

    [LibraryImport(CoreFoundationPath)]
    private static partial double CFDateGetAbsoluteTime(IntPtr date);

    [LibraryImport(CoreFoundationPath)]
    private static partial IntPtr CFDictionaryCreate(IntPtr allocator, IntPtr[] keys, IntPtr[] values, nint count, IntPtr keyCallBacks, IntPtr valueCallBacks);

    /// <summary>Owns the CoreFoundation objects created for one call and releases them together.</summary>
    private sealed class CfScope : IDisposable
    {
        private readonly List<IntPtr> _owned = [];

        public IntPtr String(string text) => Own(CFStringCreateWithCString(IntPtr.Zero, text, KCFStringEncodingUTF8));

        public IntPtr Data(byte[] bytes) => Own(CFDataCreate(IntPtr.Zero, bytes, bytes.Length));

        public IntPtr Dictionary(params (IntPtr Key, IntPtr Value)[] pairs)
        {
            var k = Keys.Value;
            return Own(CFDictionaryCreate(
                IntPtr.Zero,
                pairs.Select(p => p.Key).ToArray(),
                pairs.Select(p => p.Value).ToArray(),
                pairs.Length,
                k.KeyCallBacks,
                k.ValueCallBacks));
        }

        public void Dispose()
        {
            foreach (var cf in _owned)
            {
                CFRelease(cf);
            }
        }

        private IntPtr Own(IntPtr cf)
        {
            if (cf == IntPtr.Zero)
            {
                throw new CredentialUnavailableException("CoreFoundation allocation failed.");
            }

            _owned.Add(cf);
            return cf;
        }
    }

    /// <summary>The framework's exported CFStringRef constants, read once by symbol.</summary>
    private sealed record Constants(
        IntPtr Class,
        IntPtr ClassGenericPassword,
        IntPtr AttrService,
        IntPtr AttrAccount,
        IntPtr AttrLabel,
        IntPtr AttrModificationDate,
        IntPtr ValueData,
        IntPtr ReturnData,
        IntPtr ReturnAttributes,
        IntPtr MatchLimit,
        IntPtr MatchLimitOne,
        IntPtr MatchLimitAll,
        IntPtr True,
        IntPtr KeyCallBacks,
        IntPtr ValueCallBacks)
    {
        public static Constants Load()
        {
            var security = NativeLibrary.Load(SecurityPath);
            var cf = NativeLibrary.Load(CoreFoundationPath);
            IntPtr Value(IntPtr library, string name) => Marshal.ReadIntPtr(NativeLibrary.GetExport(library, name));
            return new Constants(
                Value(security, "kSecClass"),
                Value(security, "kSecClassGenericPassword"),
                Value(security, "kSecAttrService"),
                Value(security, "kSecAttrAccount"),
                Value(security, "kSecAttrLabel"),
                Value(security, "kSecAttrModificationDate"),
                Value(security, "kSecValueData"),
                Value(security, "kSecReturnData"),
                Value(security, "kSecReturnAttributes"),
                Value(security, "kSecMatchLimit"),
                Value(security, "kSecMatchLimitOne"),
                Value(security, "kSecMatchLimitAll"),
                Value(cf, "kCFBooleanTrue"),
                NativeLibrary.GetExport(cf, "kCFTypeDictionaryKeyCallBacks"),
                NativeLibrary.GetExport(cf, "kCFTypeDictionaryValueCallBacks"));
        }
    }
}
