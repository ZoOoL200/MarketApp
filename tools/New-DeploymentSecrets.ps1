<#
Generates the secrets the API needs in production, on YOUR computer. Nothing is sent anywhere.
Run:  powershell -ExecutionPolicy Bypass -File tools\New-DeploymentSecrets.ps1
It writes deployment-secrets.txt next to where you run it (never commit it, never paste it in a chat).
Copy each value into the Render dashboard, then delete the file.
#>
$out = Join-Path (Get-Location) 'deployment-secrets.txt'

# 1) JWT signing key: 32 random bytes, Base64.
$bytes = New-Object byte[] 32
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($bytes); $rng.Dispose()
$jwt = [Convert]::ToBase64String($bytes)

# 2) Certificate that encrypts the Data Protection keys stored in the database (password-reset codes, cookies).
$pfxPassBytes = New-Object byte[] 24
$rng2 = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$rng2.GetBytes($pfxPassBytes); $rng2.Dispose()
$pfxPass = [Convert]::ToBase64String($pfxPassBytes)
$rsa = [System.Security.Cryptography.RSA]::Create(2048)
$req = New-Object System.Security.Cryptography.X509Certificates.CertificateRequest('CN=MarketApp DataProtection', $rsa, [System.Security.Cryptography.HashAlgorithmName]::SHA256, [System.Security.Cryptography.RSASignaturePadding]::Pkcs1)
$cert = $req.CreateSelfSigned([DateTimeOffset]::UtcNow.AddDays(-1), [DateTimeOffset]::UtcNow.AddYears(20))
$pfx = [Convert]::ToBase64String($cert.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Pfx, $pfxPass))

@(
  "Jwt__SigningKeyBase64=$jwt",
  "DataProtection__CertificateBase64=$pfx",
  "DataProtection__CertificatePassword=$pfxPass"
) | Set-Content -Path $out -Encoding ascii
Write-Host "Written to $out. Keep a safe copy: losing the certificate makes stored keys unreadable (users sign in again)."
