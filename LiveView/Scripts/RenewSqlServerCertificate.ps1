# Creates a new TLS certificate for a local SQL Server instance and makes the instance use it.
# LiveView connects with Encrypt=True and validates the certificate of the server; it offers this script (run as administrator)
# when the certificate expired or is not trusted.
#  - The certificate is self-signed, valid for 10 years, for localhost and the computer name.
#  - The SQL Server service account gets read access to its private key.
#  - It is trusted on the whole machine (LocalMachine\Root), so services running under other accounts accept it too.
#  - The SQL Server service is restarted.
#  -CheckOnly only shows what it would do (no administrator rights needed).
param(
    [string]$InstanceName = 'SQLEXPRESS',
    [switch]$CheckOnly
)

$ErrorActionPreference = 'Stop'

try {
    # The 64-bit view of the registry: a 32-bit PowerShell (started by the 32-bit LiveView) would not see the keys of a 64-bit SQL Server.
    $localMachine = [Microsoft.Win32.RegistryKey]::OpenBaseKey([Microsoft.Win32.RegistryHive]::LocalMachine, [Microsoft.Win32.RegistryView]::Registry64)
    $instanceNames = $localMachine.OpenSubKey('SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL')
    $instanceKey = if ($instanceNames) { $instanceNames.GetValue($InstanceName) } else { $null }
    if (-not $instanceKey) {
        throw "There is no SQL Server instance named '$InstanceName' on this computer."
    }

    $netLibPath = "SOFTWARE\Microsoft\Microsoft SQL Server\$instanceKey\MSSQLServer\SuperSocketNetLib"

    $serviceName = if ($InstanceName -eq 'MSSQLSERVER') { 'MSSQLSERVER' } else { "MSSQL`$$InstanceName" }
    $serviceAccount = (Get-CimInstance Win32_Service -Filter "Name='$serviceName'").StartName
    if (-not $serviceAccount) {
        $serviceAccount = "NT Service\$serviceName"
    }

    if ($CheckOnly) {
        $current = $localMachine.OpenSubKey($netLibPath).GetValue('Certificate')
        Write-Host "Instance $InstanceName ($instanceKey), service $serviceName as $serviceAccount, current certificate: $current"
        exit 0
    }

    # SQL Server needs a key exchange key of the legacy SChannel provider.
    $certificate = New-SelfSignedCertificate `
        -DnsName 'localhost', $env:COMPUTERNAME `
        -CertStoreLocation 'Cert:\LocalMachine\My' `
        -FriendlyName "SQL Server $InstanceName" `
        -Provider 'Microsoft RSA SChannel Cryptographic Provider' `
        -KeySpec KeyExchange `
        -KeyLength 2048 `
        -KeyExportPolicy NonExportable `
        -NotAfter (Get-Date).AddYears(10)

    $keyName = $certificate.PrivateKey.CspKeyContainerInfo.UniqueKeyContainerName
    $keyPath = Join-Path $env:ProgramData "Microsoft\Crypto\RSA\MachineKeys\$keyName"
    $acl = Get-Acl $keyPath
    $acl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($serviceAccount, 'Read', 'Allow')))
    Set-Acl $keyPath $acl

    $root = New-Object System.Security.Cryptography.X509Certificates.X509Store('Root', 'LocalMachine')
    $root.Open('ReadWrite')
    $root.Add([System.Security.Cryptography.X509Certificates.X509Certificate2]::new($certificate.RawData))
    $root.Close()

    $netLib = $localMachine.OpenSubKey($netLibPath, $true)
    $netLib.SetValue('Certificate', $certificate.Thumbprint.ToLowerInvariant(), [Microsoft.Win32.RegistryValueKind]::String)
    $netLib.Close()

    Restart-Service $serviceName -Force
    Write-Host "SQL Server $InstanceName uses certificate $($certificate.Thumbprint), valid until $($certificate.NotAfter)."
    exit 0
}
catch {
    Write-Host "The certificate could not be renewed: $($_.Exception.Message)" -ForegroundColor Red
    Start-Sleep -Seconds 15
    exit 1
}
