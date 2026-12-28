using System;
using System.Collections.Generic;

namespace RepoTry
{
    internal enum Category { Build, Test, Cache, Dependency, Release }

    internal sealed class Artifact
    {
        public string Root, Repo, Path, Signature;
        public Category Kind;
        public long Bytes, Files;
        public DateTime LastUtc;
        // A nonempty Block explains why this folder cannot be selected.
        public string Block;
        public bool Allowed { get { return string.IsNullOrEmpty(Block); } }
        public bool Selected { get; set; }
    }

    internal sealed class ScanReport
    {
        public readonly List<Artifact> Items = new List<Artifact>();
        public readonly List<string> Warnings = new List<string>();
        public int RepoCount;
    }
}
