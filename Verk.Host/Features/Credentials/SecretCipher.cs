using System.Security.Cryptography;
using System.Text;

namespace Verk.Host.Features.Credentials;

public sealed class SecretCipher
{
    private const int KeySize = 32;
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly byte[] key;

    private SecretCipher(byte[] key) => this.key = key;

    public static SecretCipher Open(string keyPath, bool createIfMissing)
    {
        if (File.Exists(keyPath))
        {
            return new SecretCipher(ReadKey(keyPath));
        }

        return createIfMissing
            ? new SecretCipher(CreateKey(keyPath))
            : throw new InvalidOperationException(
                $"The master key {keyPath} is missing, so the stored credentials can't be decrypted. Restore the key file or point Verk:MasterKeyPath at it.");
    }

    public byte[] Encrypt(string name, string value)
    {
        var plaintext = Encoding.UTF8.GetBytes(value);
        var sealedValue = new byte[NonceSize + TagSize + plaintext.Length];
        var nonce = sealedValue.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plaintext, sealedValue.AsSpan(NonceSize + TagSize), sealedValue.AsSpan(NonceSize, TagSize), Encoding.UTF8.GetBytes(name));

        return sealedValue;
    }

    public string Decrypt(Credential credential) => Decrypt(credential.Name, credential.EncryptedValue);

    public string Decrypt(string name, byte[] encryptedValue)
    {
        var sealedValue = encryptedValue.AsSpan();
        var plaintext = new byte[sealedValue.Length - NonceSize - TagSize];

        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(sealedValue[..NonceSize], sealedValue[(NonceSize + TagSize)..], sealedValue.Slice(NonceSize, TagSize), plaintext, Encoding.UTF8.GetBytes(name));
        }
        catch (AuthenticationTagMismatchException)
        {
            throw new InvalidOperationException(
                $"Secret '{name}' can't be decrypted: the master key is not the one it was saved with.");
        }

        return Encoding.UTF8.GetString(plaintext);
    }

    private static byte[] ReadKey(string keyPath)
    {
        var key = Convert.FromBase64String(File.ReadAllText(keyPath).Trim());

        return key.Length == KeySize
            ? key
            : throw new InvalidOperationException($"The master key {keyPath} must be {KeySize} random bytes, base64-encoded.");
    }

    private static byte[] CreateKey(string keyPath)
    {
        var key = RandomNumberGenerator.GetBytes(KeySize);
        Directory.CreateDirectory(Path.GetDirectoryName(keyPath)!);

        var fileOptions = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            fileOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using var file = new StreamWriter(keyPath, Encoding.ASCII, fileOptions);
        file.Write(Convert.ToBase64String(key));

        return key;
    }
}
