INSERT INTO Recorders
    (MachineName, Address, Port, CertificateHash, EncryptedAccessKey, LastSeen, Version)
VALUES
    (@MachineName, @Address, @Port, @CertificateHash, @EncryptedAccessKey, @LastSeen, @Version);
