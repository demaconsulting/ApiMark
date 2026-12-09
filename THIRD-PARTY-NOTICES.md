# Third-Party Notices

ApiMark is licensed under the MIT License (see `LICENSE`). The ApiMark NuGet packages
(`DemaConsulting.ApiMark.Tool` and `DemaConsulting.ApiMark.MSBuild`) include or depend on the
third-party components listed below. This file reproduces the notices those components require.

## VHDL-2008 grammar (`vhdl2008.g4`) and the parser generated from it

- **Used for**: the VHDL front end. The C# lexer and parser in `src/ApiMark.Vhdl/VhdlAst/Antlr/` are
  generated from this grammar and compiled into `ApiMark.Vhdl.dll`.
- **Origin**: the `antlr/grammars-v4` repository,
  <https://github.com/antlr/grammars-v4/tree/master/vhdl/vhdl2008>. The author and the earlier grammar it is based
  on are named in the file header, quoted below.
- **License stated in the file header**: GNU General Public License, version 3 or (at your option) any
  later version (SPDX: `GPL-3.0-or-later`).
- **Copyright**: Copyright (C) 2025 ANTLR Grammars

The grammar header reads:

```text
Copyright (C) 2025 ANTLR Grammars

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
GNU General Public License for more details.

You may have received a copy of the GNU General Public License
along with this program.  If not, see <http://www.gnu.org/licenses/>.

Author : Lucas Moss <48305572+LucasMoss@users.noreply.github.com>

This grammar is based on the VHDL grammar by Denis Gavrish in the
ANTLR Grammars v4 repository : <https://github.com/antlr/grammars-v4>
```

The full text of the GNU General Public License, version 3, is available at
<https://www.gnu.org/licenses/gpl-3.0.html>. The complete corresponding source of the grammar is in
the ApiMark repository at `src/ApiMark.Vhdl/VhdlAst/Antlr/vhdl2008.g4`.

## ANTLR 4 C# runtime (`Antlr4.Runtime.Standard` 4.13.1)

- **License**: BSD-3-Clause
- **Copyright**: Copyright (c) 2012-2020 The ANTLR Project. All rights reserved.
- **Source**: <https://github.com/antlr/antlr4>

```text
Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice,
   this list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its contributors
   may be used to endorse or promote products derived from this software
   without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

## MIT-licensed components

The following components are licensed under the MIT License. Their copyright holders and license
identifiers are taken from the package metadata (nuspec) of the versions ApiMark references.

```text
DemaConsulting.HelpCards 0.1.0                   Copyright DEMA Consulting
DemaConsulting.TestResults 1.7.0                 Copyright DEMA Consulting
Mono.Cecil 0.11.6                                Jb Evain
Microsoft.Extensions.FileSystemGlobbing 8.0.0    (c) Microsoft Corporation. All rights reserved.
```

The MIT License text is available at <https://licenses.nuget.org/MIT>.
