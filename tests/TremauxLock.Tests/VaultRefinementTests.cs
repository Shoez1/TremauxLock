public sealed class VaultRefinementTests
{
    private const string ValidPassword = "SenhaForte!2026";

    [Fact]
    public async Task EnsureWorkspace_RollsBackInterruptedLockEvenWithStaleMetadata()
    {
        using var stale = new TempVault();
        stale.CreateWorkspace();
        stale.WriteFile("antigo.txt", "antigo");
        await stale.Service.LockVaultAsync(ValidPassword, null);
        Directory.Delete(stale.LockedFolder, true);

        using var current = new TempVault();
        current.CreateWorkspace();
        current.WriteFile("novo.txt", "conteudo novo");
        await current.Service.LockVaultAsync("OutraSenha!2026", null);

        CopyDirectory(current.LockedFolder, stale.LockedFolder);
        File.Copy(current.MetadataPath, stale.MetadataPath + ".pending", overwrite: true);
        string backup = Path.Combine(stale.Root, "private.plain.backup");
        Directory.CreateDirectory(backup);
        File.WriteAllText(Path.Combine(backup, "novo.txt"), "conteudo novo");

        stale.Service.EnsureWorkspace();

        Assert.True(File.Exists(Path.Combine(stale.WorkingFolder, "novo.txt")));
        Assert.Equal("conteudo novo", File.ReadAllText(Path.Combine(stale.WorkingFolder, "novo.txt")));
        Assert.False(Directory.Exists(stale.LockedFolder));
        Assert.False(File.Exists(stale.MetadataPath));
        Assert.False(File.Exists(stale.MetadataPath + ".pending"));
        Assert.False(Directory.Exists(backup));
        Assert.False(stale.Service.RecoveryNoticeIsWarning);
        Assert.Contains("interromp", stale.Service.RecoveryNotice, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(VaultState.Unlocked, stale.Service.GetOverview().State);
    }

    [Fact]
    public async Task EnsureWorkspace_PromotesPendingMetadataWhenPlaintextBackupIsMissing()
    {
        using var temp = new TempVault();
        temp.CreateWorkspace();
        temp.WriteFile("nota.txt", "conteudo");
        await temp.Service.LockVaultAsync(ValidPassword, null);
        File.Move(temp.MetadataPath, temp.MetadataPath + ".pending");

        temp.Service.EnsureWorkspace();

        Assert.True(File.Exists(temp.MetadataPath));
        Assert.False(File.Exists(temp.MetadataPath + ".pending"));
        Assert.Contains("interromp", temp.Service.RecoveryNotice, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(VaultState.Locked, temp.Service.GetOverview().State);

        UnlockResult unlockResult = await temp.Service.UnlockVaultWithPasswordAsync(ValidPassword, null);

        Assert.Equal(1, unlockResult.FileCount);
        Assert.Equal("conteudo", File.ReadAllText(Path.Combine(temp.WorkingFolder, "nota.txt")));
    }

    [Fact]
    public async Task EnsureWorkspace_CleansEncryptedBackupAndStaleMetadataWhenVaultIsUnlocked()
    {
        using var temp = new TempVault();
        temp.CreateWorkspace();
        temp.WriteFile("nota.txt", "conteudo");
        await temp.Service.LockVaultAsync(ValidPassword, null);
        string metadataJson = File.ReadAllText(temp.MetadataPath);
        await temp.Service.UnlockVaultWithPasswordAsync(ValidPassword, null);

        File.WriteAllText(temp.MetadataPath, metadataJson);
        string encryptedBackup = temp.LockedFolder + ".encrypted.backup";
        Directory.CreateDirectory(encryptedBackup);
        File.WriteAllText(Path.Combine(encryptedBackup, "resto.tmx"), "resto");

        temp.Service.EnsureWorkspace();

        Assert.False(File.Exists(temp.MetadataPath));
        Assert.False(Directory.Exists(encryptedBackup));
        Assert.Equal(VaultState.Unlocked, temp.Service.GetOverview().State);
        Assert.Contains("Metadados obsoletos", temp.Service.RecoveryNotice, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task EnsureWorkspace_RemovesOrphanMetadataAndCreatesCleanWorkspace()
    {
        using var temp = new TempVault();
        temp.CreateWorkspace();
        temp.WriteFile("a.txt", "a");
        await temp.Service.LockVaultAsync(ValidPassword, null);
        Directory.Delete(temp.LockedFolder, true);

        temp.Service.EnsureWorkspace();

        Assert.False(File.Exists(temp.MetadataPath));
        Assert.True(Directory.Exists(temp.WorkingFolder));
        Assert.False(Directory.Exists(temp.LockedFolder));
        Assert.Equal(VaultState.Empty, temp.Service.GetOverview().State);
        Assert.True(temp.Service.RecoveryNoticeIsWarning);
    }

    [Fact]
    public async Task EnsureWorkspace_PreservesBackupsInConflictStateAndFlagsWarning()
    {
        using var temp = new TempVault();
        temp.CreateWorkspace();
        temp.WriteFile("a.txt", "a");
        await temp.Service.LockVaultAsync(ValidPassword, null);

        Directory.CreateDirectory(temp.WorkingFolder);
        File.WriteAllText(Path.Combine(temp.WorkingFolder, "manual.txt"), "x");
        string backup = Path.Combine(temp.Root, "private.plain.backup");
        Directory.CreateDirectory(backup);
        File.WriteAllText(Path.Combine(backup, "salvo.txt"), "y");
        string encryptedBackup = temp.LockedFolder + ".encrypted.backup";
        Directory.CreateDirectory(encryptedBackup);

        temp.Service.EnsureWorkspace();

        Assert.True(Directory.Exists(backup));
        Assert.True(Directory.Exists(encryptedBackup));
        Assert.Equal(VaultState.Inconsistent, temp.Service.GetOverview().State);
        Assert.True(temp.Service.RecoveryNoticeIsWarning);
        Assert.Contains("conflito", temp.Service.RecoveryNotice, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task EnsureWorkspace_RestoresPlaintextBackupWithStaleMetadataAndNoLockedFolder()
    {
        using var temp = new TempVault();
        temp.CreateWorkspace();
        temp.WriteFile("antigo.txt", "antigo");
        await temp.Service.LockVaultAsync(ValidPassword, null);
        Directory.Delete(temp.LockedFolder, true);

        string backup = Path.Combine(temp.Root, "private.plain.backup");
        Directory.CreateDirectory(backup);
        File.WriteAllText(Path.Combine(backup, "restaurado.txt"), "conteudo");
        Directory.CreateDirectory(temp.LockedFolder + ".pending");

        temp.Service.EnsureWorkspace();

        Assert.True(File.Exists(Path.Combine(temp.WorkingFolder, "restaurado.txt")));
        Assert.False(Directory.Exists(backup));
        Assert.False(File.Exists(temp.MetadataPath));
        Assert.False(Directory.Exists(temp.LockedFolder + ".pending"));
        Assert.Equal(VaultState.Unlocked, temp.Service.GetOverview().State);
        Assert.Contains("interromp", temp.Service.RecoveryNotice, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetOverview_TreatsEmptyPrivateFolderWithLeftoverMetadataAsEmpty()
    {
        using var temp = new TempVault();
        temp.CreateWorkspace();
        temp.WriteFile("a.txt", "a");
        await temp.Service.LockVaultAsync(ValidPassword, null);
        string metadataJson = File.ReadAllText(temp.MetadataPath);

        Directory.Delete(temp.LockedFolder, true);
        Directory.CreateDirectory(temp.WorkingFolder);
        File.SetAttributes(temp.MetadataPath, FileAttributes.Normal);
        File.WriteAllText(temp.MetadataPath, metadataJson);

        VaultOverview overview = temp.Service.GetOverview();

        Assert.Equal(VaultState.Empty, overview.State);
        Assert.Equal(0, overview.FileCount);
    }

    [Fact]
    public async Task LockVault_WhenPrivateFolderChangesMidLock_AbortsAndRestoresWorkspace()
    {
        using var temp = new TempVault();
        temp.CreateWorkspace();
        temp.WriteFile("a.txt", "conteudo");
        bool injected = false;
        var progress = new InlineProgress<VaultProgress>(_ =>
        {
            if (!injected)
            {
                injected = true;
                File.WriteAllText(Path.Combine(temp.WorkingFolder, "b.txt"), "novo");
            }
        });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => temp.Service.LockVaultAsync(ValidPassword, progress));

        Assert.True(injected);
        Assert.True(Directory.Exists(temp.WorkingFolder));
        Assert.True(File.Exists(Path.Combine(temp.WorkingFolder, "a.txt")));
        Assert.True(File.Exists(Path.Combine(temp.WorkingFolder, "b.txt")));
        Assert.False(Directory.Exists(temp.LockedFolder));
        Assert.False(Directory.Exists(temp.LockedFolder + ".pending"));
        Assert.False(File.Exists(temp.MetadataPath));
        Assert.False(File.Exists(temp.MetadataPath + ".pending"));
        Assert.Equal(VaultState.Unlocked, temp.Service.GetOverview().State);
    }

    private static void CopyDirectory(string source, string destination)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = false,
            AttributesToSkip = FileAttributes.ReparsePoint
        };

        Directory.CreateDirectory(destination);
        foreach (string directory in Directory.EnumerateDirectories(source, "*", options))
        {
            Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, directory)));
        }

        foreach (string file in Directory.EnumerateFiles(source, "*", options))
        {
            string target = Path.Combine(destination, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    private sealed class InlineProgress<T> : IProgress<T>
    {
        private readonly Action<T> callback;

        public InlineProgress(Action<T> callback)
        {
            this.callback = callback;
        }

        public void Report(T value) => callback(value);
    }
}
