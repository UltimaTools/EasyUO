NeoEzUO third-party notices
===========================

NeoEzUO's original code is proprietary under the terms in LICENSE. It is closed
source for now; the license reserves all source rights. The NeoEzUO license
permits personal, non-commercial use and free redistribution of complete,
unmodified release packages; commercial use requires a separate written
license. The program is also built on work by other people, and those portions
keep their own licenses. This file reproduces the notices and license texts
that those licenses require.

In short:

- Cheffe's original EasyUO is BSD 2-Clause.
- The EasyUO Reforged Pascal port is BSD 2-Clause.
- The pathfinder rules ported from ClassicUO are BSD 2-Clause.
- The Lazarus general-purpose icons are CC0 1.0 (public-domain dedication).
- The .NET runtime used by the self-contained build and by the NativeAOT
  `uo.dll` is MIT.
- Ultima Online client data is not redistributed with NeoEzUO. The test
  fixtures that contain it are development-only and are not part of a release.

Reference copies of the license texts are in `licenses/`. The sections below
are the combined notice and take precedence if the two ever differ.

The EasyUO name and the Ultima Online name remain the property of their
respective owners. NeoEzUO is an independent project. It is not affiliated
with, endorsed by, or an official continuation of the original EasyUO project,
and it is not affiliated with or endorsed by Electronic Arts, Broadsword or the
Ultima Online team.


1. EasyUO and the EasyUO Reforged Pascal port
---------------------------------------------

  Original EasyUO:                Copyright (c) 2000-2015, Cheffe
  EasyUO Reforged (Pascal port):  Copyright (c) 2026, the EasyUO Reforged contributors

The original EasyUO was distributed under the "Simplified BSD License" text
that also carried the FreeBSD Project's optional views-and-conclusions clause:

  The views and conclusions contained in the software and documentation are
  those of the authors and should not be interpreted as representing official
  policies, either expressed or implied, of the FreeBSD Project.

That clause referred specifically to the FreeBSD Project and has no bearing on
EasyUO; the inherited EasyUO portions are redistributed under the equivalent
standard BSD 2-Clause License reproduced below. It is reproduced here only to
preserve the wording of the license the original was shipped under.

The EasyUO Reforged Pascal port, from which this C# program is derived, is
released under the same BSD 2-Clause License with the copyright line above.

BSD 2-Clause License
--------------------

Copyright (c) 2000-2015, Cheffe
Copyright (c) 2026, the EasyUO Reforged contributors

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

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

The last publicly released EasyUO source was published at
<http://www.easyuo.com/cheffe/EasyUO_Source.zip>; its author described it as
deprecated. The Pascal port is at <https://github.com/UltimaTools/EasyUOReforged>.


2. ClassicUO
------------

The pathfinder's step rules and land heights were ported from ClassicUO
(<https://github.com/ClassicUO/ClassicUO>: `Pathfinder.cs`, `Land.cs` and
`Constants.cs` under `src/ClassicUO.Client/Game`). ClassicUO is BSD 2-Clause:

  Copyright (c) 2025, andreakarasho
  All rights reserved.

  Redistribution and use in source and binary forms, with or without
  modification, are permitted provided that the following conditions are met:

  - Redistributions of source code must retain the above copyright notice, this
    list of conditions and the following disclaimer.

  - Redistributions in binary form must reproduce the above copyright notice,
    this list of conditions and the following disclaimer in the documentation
    and/or other materials provided with the distribution.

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


3. Lazarus general-purpose icons
--------------------------------

The 16x16 toolbar/menu icons and the 24x24 palette glyphs come from the
Lazarus `general_purpose` and `components` image sets by Roland Hahn, released
under CC0 1.0 Universal (public-domain dedication):

  <https://creativecommons.org/publicdomain/zero/1.0/>

CC0 requires no attribution. The credit is kept because the icons are someone
else's work and because the Pascal build records their source in
`tools/EUOMenuDesigner/make_icons.py` and `easyuo/mainiconsdata.pas`.


4. .NET runtime
---------------

The self-contained NeoEzUO executables and the NativeAOT `uo.dll` include code
from the .NET runtime. It is licensed under the MIT License:

  Copyright (c) .NET Foundation and Contributors

  Permission is hereby granted, free of charge, to any person obtaining a copy
  of this software and associated documentation files (the "Software"), to deal
  in the Software without restriction, including without limitation the rights
  to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
  copies of the Software, and to permit persons to whom the Software is
  furnished to do so, subject to the following conditions:

  The above copyright notice and this permission notice shall be included in
  all copies or substantial portions of the Software.

  THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
  IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
  FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
  AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
  LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
  OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
  SOFTWARE.


5. Documentation from the EasyUO wiki
-------------------------------------

The Pascal project's documentation site contains reference text derived from
the EasyUO community wiki (<http://wiki.easyuo.com/>, archived at
<https://github.com/ilpersi/easyuo-wiki-archive>). That text is licensed under
the GNU Free Documentation License, Version 1.2. If any of that documentation
is included in a NeoEzUO package, the full GFDL 1.2 text and the original page
attribution must be included with it. The C# release does not include the
wiki-derived site; `PORTING.md` and the project-authored `docs/` are original
texts.


6. Ultima Online client data and test fixtures
----------------------------------------------

Ultima Online's client data (the `.mul`, `.uop` and map files, artwork and
related game data) belongs to Electronic Arts / Broadsword and is not covered
by the BSD licenses above. NeoEzUO does not redistribute that data in a
release. The repository's `tests/fixtures/` copies small data files and
recorded MENU captures solely for development tests; they are not part of the
shipped runtime and are not relicensed by NeoEzUO.

The MENU recordings and golden reports in `tests/fixtures/menu16/` were
recorded from the original EasyUO 1.6 implementation for behavioural testing.


7. Credits
----------

- **Cheffe** created EasyUO and maintained it from 2000 to 2015. Its design,
  documentation and last public source made both the Pascal port and this C#
  program possible. Thank you.
- **The EasyUO Reforged Pascal contributors** wrote the reference port and its
  golden fixtures.
- **ClassicUO** (andreakarasho and contributors) provided the pathfinder rules
  and land-height model.
- **Roland Hahn / Lazarus** provided the general-purpose icon set (CC0).
- **The EasyUO and ScriptUO communities** documented and explored the scripting
  language and the 1.6 MENU logic. No text or code from those discussions is
  included here; this is an acknowledgement, not a license notice.

EasyUO and Ultima Online are the property of their respective owners. NeoEzUO
comes with no warranty. The program reads and writes another process's memory;
using it may violate the Ultima Online Terms of Service, and it is not
affiliated with or endorsed by Electronic Arts or Broadsword.
