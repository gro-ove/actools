// See Linux/AcTools/Compat/GlobalUsings.cs: keep using the SystemHalf type the shared code was written against.
global using Half = SystemHalf.Half;

// Shared files that call GetValueOrDefault() on read-only dictionaries got it from AcTools on Windows; .NET has it here.
global using System.Collections.Generic;
