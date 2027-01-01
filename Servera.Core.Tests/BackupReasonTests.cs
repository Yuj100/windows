using Servera.Core.Backups;

namespace Servera.Core.Tests;

/// <summary>Why backups fail, as the tools print it: the cases of the dashboard's <c>reasons.test.ts</c> and <c>problems.test.ts</c>.</summary>
public class BackupReasonTests
{
    private const string Full = "The server’s disk is full. Make room on it, then try again.";

    [Theory]
    [InlineData("dump exited with code 1: pg_dump: error: could not write to file: No space left on device", Full)]
    [InlineData("write /var/lib/servera-agent/backups/x.partial: no space left on device", Full)]
    [InlineData("dump exited with code 1: pg_dump: error: connection to server at \"127.0.0.1\", port 5432 failed: FATAL:  the database system is in recovery mode", "The database had crashed and was recovering.")]
    [InlineData("dump exited with code 1: AUTH failed: WRONGPASS invalid username-password pair or user is disabled.", "The database refuses the password in its variables: it was changed in only one of the two places.")]
    [InlineData("restore failed: exit 1: pg_restore: error: could not execute query: ERROR:  extension \"vector\" is not available", "The extension vector is missing in the database’s image.")]
    [InlineData("could not access file \"$libdir/postgis-3\": No such file or directory", "The extension postgis-3 is missing in the database’s image.")]
    [InlineData("dump exited with code 137: ", "It was stopped from outside, most likely for lack of memory.")]
    [InlineData("container db-0 is not running", "It was stopped or deployed again meanwhile.")]
    [InlineData("node is offline", "Its server is offline.")]
    // Otherwise it stays as it was written, without how the tool was called.
    [InlineData("dump exited with code 1: pg_dump: error: could not receive data from WAL stream", "Could not receive data from WAL stream")]
    [InlineData("dump exited with code 1: ", "The server gave no reason.")]
    [InlineData(null, "The server gave no reason.")]
    [InlineData("node1 keeps this backup and is offline", "node1 keeps this backup and is offline")]
    // What a storage answered stands without the names of its files.
    [InlineData("the backup's file on this server is damaged, and its copy elsewhere could not be read: s3 get backups/e/s/20261222T054508Z.dump.age: 507 Insufficient Storage",
        "The backup’s file on this server is damaged, and its copy elsewhere could not be read: 507 Insufficient Storage")]
    [InlineData("replay the binary log: binlog.000006: the backup's file is not on this server, and its copy elsewhere could not be read: decrypt b/e/s/binlog.000006.age: Please reduce your request rate.",
        "A file of the log is not on this server, and its copy elsewhere could not be read: the storage is too busy right now.")]
    public void AFailureIsSaidInWords(string? error, string says) => Assert.Equal(says, BackupReason.Of(error));

    [Theory]
    [InlineData("pg_dump: error: connection to server at \"db.example.com\" (203.0.113.7), port 5432 failed: Connection refused Is the server running on that host and accepting TCP/IP connections?", "The other database refuses the connection. Check its address and its port.")]
    [InlineData("pg_dump: error: could not translate host name \"no-such.test\" to address: Name or service not known", "There is no server named no-such.test.")]
    [InlineData("ERROR 2005 (HY000): Unknown MySQL server host 'no-such.test' (-2)", "There is no server named no-such.test.")]
    [InlineData("can't create session: failed to connect to mongodb://h/: server selection error: context deadline exceeded, Last error: dial tcp: lookup no-such.test on 127.0.0.11:53: no such host", "There is no server named no-such.test.")]
    [InlineData("Could not connect to Valkey at no-such.test:6379: Name does not resolve", "There is no server named no-such.test.")]
    [InlineData("ERROR 2003 (HY000): Can't connect to MySQL server on 'h:1' (111)", "The other database refuses the connection. Check its address and its port.")]
    [InlineData("ERROR 2003 (HY000): Can't connect to MySQL server on 'h:1' (110)", "The other database does not answer. Check its address, and that it lets this server in.")]
    [InlineData("nothing was changed: ERROR 1045 (28000): Access denied for user 'a'@'10.0.0.1' (using password: YES)", "The other database refuses this user or password.")]
    [InlineData("pg_dump: error: connection to server at \"h\" (1.2.3.4), port 5432 failed: FATAL:  database \"shop\" does not exist", "There is no database named shop there.")]
    [InlineData("pg_dump: error: aborting because of server version mismatch pg_dump: detail: server version: 18.1 (Debian 18.1-1.pgdg13+1); pg_dump version: 17.6", "The other database is PostgreSQL 18, this one 17. It can only be copied into one that is as new.")]
    public void AnImportThatNeverReadTheOtherDatabaseChangedNothing(string error, string says) => Assert.Equal((says, true), BackupReason.Restore("import", error));

    [Fact]
    public void OnceThisSideWasReachedNobodySaysThatNothingChanged()
    {
        Assert.Equal((Full, false), BackupReason.Restore("import", "ERROR:  could not extend file \"base/1\": No space left on device"));
        Assert.Equal(("The database did not answer.", false), BackupReason.Restore("import", "psql: error: connection to server at \"127.0.0.1\", port 5432 failed: Connection refused"));
        Assert.Equal(("The database did not answer.", false), BackupReason.Restore("backup", "connection refused"));
    }

    [Theory]
    [InlineData("import", "safety backup failed, nothing was copied: write x: no space left on device")]
    [InlineData("backup", "safety backup before restore failed, restore aborted: write x: no space left on device")]
    public void TheBackupMadeFirstMayBeWhatFailed(string kind, string error) => Assert.Equal(($"What it holds now could not be backed up first. {Full}", true), BackupReason.Restore(kind, error));

    [Theory]
    [InlineData("ssh u1.example.com:23: ssh: handshake failed: ssh: unable to authenticate, attempted methods [none password], no supported methods remain", "It refuses this user or password")]
    [InlineData("ssh box:23: ssh: handshake failed: sftp host key does not match the pinned key", "It shows another identity than the one you trusted")]
    [InlineData("sftp private key: ssh: no key found", "The private key cannot be read")]
    [InlineData("connect box:23: dial tcp: lookup box: no such host", "There is no server with this name")]
    [InlineData("connect box:22: dial tcp 10.0.0.1:22: connect: connection refused", "It refuses the connection")]
    [InlineData("connect box:22: dial tcp 10.0.0.1:22: i/o timeout", "It does not answer")]
    [InlineData("sftp mkdir: permission denied", "The user may not write to this folder")]
    [InlineData("s3 put x: The specified bucket does not exist", "There is no bucket with this name")]
    [InlineData("s3 put x: The Access Key Id you provided does not exist in our records.", "It does not know this access key")]
    [InlineData("s3 put x: The request signature we calculated does not match the signature you provided. Check your key and signing method.", "The secret key is not the one of this access key")]
    [InlineData("s3 put x: Access Denied.", "The key may not use this bucket")]
    [InlineData("s3 put x: The authorization header is malformed; the region 'eu-west-1' is wrong; expecting 'eu-central-1'", "The bucket is in eu-central-1")]
    [InlineData("s3 put x: Please reduce your request rate.", "It is too busy right now")]
    [InlineData("s3 put x: 507 Insufficient Storage", null)]
    public void WhatAStorageAnswersIsSaidInWords(string answer, string? says) => Assert.Equal(says, StorageProblem.Of(answer)?.Summary);

    [Theory]
    [InlineData("connect box:22: i/o timeout", "The storage does not answer. Check the address, and that it lets this server in.")]
    [InlineData("s3 put x: The specified bucket does not exist", "There is no bucket with this name. Create it there first, or check its name and region.")]
    [InlineData("x509: certificate has expired", "The storage’s certificate is not valid. Check the address: the certificate has to be for it.")]
    [InlineData("s3 put x: Please reduce your request rate.", "The storage is too busy right now.")]
    [InlineData("upload 00000001000000000000003E: s3 put wal/e/s/00000001000000000000003E: 507 Insufficient Storage", "507 Insufficient Storage")]
    [InlineData("binlog.000002: sftp write: connection lost", "sftp write: connection lost")]
    public void AStorageIsNamedWhereNothingBeforeDoes(string answer, string says) => Assert.Equal(says, StorageProblem.Reason(answer));

    /// <summary>Most often it is the storage that does not take a copy, else what is read here to copy it.</summary>
    [Theory]
    [InlineData("connect box:22: i/o timeout", "The storage does not answer. Check the address, and that it lets this server in.")]
    [InlineData("no such container: db-0", "It was stopped or deployed again meanwhile.")]
    [InlineData(null, "The server gave no reason.")]
    public void ACopyThatFailedSaysWhoseFaultItIs(string? error, string says) => Assert.Equal(says, BackupReason.Elsewhere(error));

    [Theory]
    [InlineData("the name is taken", "The name is taken")]
    [InlineData("this project isn't yours", "This project isn’t yours")]
    [InlineData("api is not running", "api is not running")]
    [InlineData("thesaurus is gone", "thesaurus is gone")]
    [InlineData("", "")]
    public void WhatTheServerSaysIsASentence(string message, string says) => Assert.Equal(says, Sentences.Of(message));
}
