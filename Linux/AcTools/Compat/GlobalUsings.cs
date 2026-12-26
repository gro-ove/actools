// .NET now has its own System.Half, which clashes with the SystemHalf package type the shared code was written
// against. Point the name at the original one everywhere so binary formats stay byte-for-byte identical.
global using Half = SystemHalf.Half;
