UPDATE Recorders SET
    MachineName = @MachineName,
    Address = @Address,
    Port = @Port,
    CertificateHash = @CertificateHash,
    EncryptedAccessKey = @EncryptedAccessKey,
    LastSeen = @LastSeen,
    Version = @Version
WHERE Id = @Id;
