// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;

namespace VellumPdf.Conformance.Rules.Graphics;

/// <summary>
/// ISO 19005-2 §6.2.8.3 tests 1–5: structural constraints on JPEG2000 image data (JPXDecode
/// image XObjects). All five tests are evaluated by a single defensive JP2 box parser.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Colour channels.</strong> Tests 1 and 5 speak of colour channels, not of every
/// component the codestream carries. A channel is a colour channel when the channel definition
/// (<c>cdef</c>) gives it a description of type 0 (ISO/IEC 15444-1 Table I.16, "colour image
/// data"; read on NEN Connect, paraphrased here), and every channel is one when no definition
/// applies. A channel with a description of type 0 and another of an opacity type counts once, as
/// colour. Type 65535 ("not specified") is not colour. A description whose channel index names no
/// channel describes nothing and is ignored. An Opacity (<c>opct</c>) box of type 0 or 1 makes the
/// last channel opacity and the others colour, and one of type 2 (a chroma key) leaves every
/// channel colour (ISO/IEC 15444-2 M.11.7.6). Channels are numbered as M.5.1.2 numbers them: by
/// component or, with a palette (<c>pclr</c>) and a component mapping (<c>cmap</c>) box, by the
/// entries of the mapping box, a palette channel having the depth of its palette column.
/// </para>
/// <para>
/// <strong>Which boxes are trusted.</strong> The table below lists each requirement the
/// clauses put on the File Type box (<c>ftyp</c>), <c>ihdr</c>, <c>bpcc</c>, <c>colr</c>,
/// <c>pclr</c>, <c>cmap</c>, <c>cdef</c>, <c>opct</c> and <c>creg</c>, where it applies, and
/// what failing it does. Of a <c>colr</c> box it covers the layout and the three fields the
/// tests read (METH, APPROX and the enumerated colour space); the precedence field and the
/// profile or vendor data are not read and have no row. It has no row for the superboxes
/// <c>jp2h</c>, <c>jpch</c> and <c>jplh</c> themselves (how many there are, where in the file)
/// or for the signature and codestream boxes. ISO/IEC 15444-1 I.5.2 and I.5.3.1 to I.5.3.6
/// were read on NEN Connect and are a paraphrase; ISO/IEC 15444-2 M.6.1.3, M.8, M.11.5.1,
/// M.11.5.2, M.11.6, M.11.7, M.11.7.2 and M.11.7.5 to M.11.7.7 are held. An effect of
/// "untrusted" means the box is not read when the row fails, and a box the rule would read is
/// left unread for no other reason. An unread <c>ihdr</c> leaves the component count and
/// depths unknown, so tests 1 and 5 report nothing; an unread <c>pclr</c>, <c>cmap</c> or
/// <c>creg</c> leaves the channels unnumbered; an unread <c>cdef</c> or <c>opct</c> leaves
/// the colour channels unknown, so test 1 and the uniformity half of test 5 report nothing,
/// while the range half of test 5 still checks every component depth and every numbered
/// channel depth. An effect of "none" means the requirement is listed, the box is read as
/// written, and the row gives the reason. A failing row stops only the reading that needs its
/// box, so an unread <c>ihdr</c>, <c>pclr</c>, <c>cmap</c> or <c>creg</c> also leaves the
/// <c>cdef</c> and <c>opct</c> rows unasked, and tests 2 to 4 still run. Each row has a
/// test in <c>PdfPreflightTests.Jpeg2000Rows.cs</c>. In the table jp2h is the JP2 Header box,
/// jpch a Codestream Header box and jplh a Compositing Layer Header box. Read, with no row: a
/// <c>cmap</c> of no entries (no channels) and a <c>cdef</c> description naming a channel the
/// file does not have.
/// </para>
/// <list type="bullet">
/// <item><description><strong>ftyp (ISO/IEC 15444-1 I.5.2; 15444-2 M.6.1.3 and
/// M.8)</strong></description></item>
/// <item><description><c>F1</c>: a file has one and only one File Type box, straight after the
/// signature box (I.5.2); a file that starts with a signature box holds one (M.6.1.3). Applies
/// to a JP2 file; for a JPX file the held text gives no count and no position. Effect: none. The
/// box says which readers can read the file and gives no channel and no depth, so the rule does
/// not read it, and a file with none, with two, or with one after the <c>jp2h</c> is read like
/// any other.</description></item>
/// <item><description><c>F2</c>: a file that conforms to 15444-1 lists at least one compatibility
/// code, and "jp2 " is one of them (I.5.2). Applies to a JP2 file. Effect: none, as
/// F1.</description></item>
/// <item><description><c>F3</c>: a file completely defined by 15444-2 has "jpx " as its brand, and
/// a file that conforms to it lists at least one compatibility code, "jpx " among them (M.8).
/// Applies to a JPX file. Effect: none, as F1.</description></item>
/// <item><description><strong>ihdr (ISO/IEC 15444-1 I.5.3.1)</strong></description></item>
/// <item><description><c>I1</c>: <c>ihdr</c> is the first box of its header (I.5.3.1).
/// Applies to <c>jp2h</c>; not asked of a <c>jpch</c>, whose contents open with a label box
/// (Figure M.13). Effect: <c>ihdr</c> untrusted.</description></item>
/// <item><description><c>I2</c>: the box is 22 bytes, so its contents are 14 (I.5.3.1).
/// Applies to <c>jp2h</c> and to <c>jpch</c> (M.11.5.1: format and structure identical).
/// Effect: <c>ihdr</c> untrusted.</description></item>
/// <item><description><c>I3</c>: NC is 1 to 16384 (I.5.3.1, Table I.5). Applies as I2.
/// Effect: <c>ihdr</c> untrusted.</description></item>
/// <item><description><c>I4</c>: BPC is 255 or has a depth of 1 to 38 in its low 7 bits, the
/// top bit being the sign; other values are reserved (Table I.6, Table M.20). Applies as I2.
/// Effect: none. A depth outside 1 to 38 is what test 5 reports, and refusing the box would
/// hide it.</description></item>
/// <item><description><c>I5</c>: when BPC is 255 a <c>bpcc</c> box is present (I.5.3.1), in
/// the header that holds the <c>ihdr</c> (M.11.5.1). Applies as I2. Effect: without one the
/// component depths are unknown.</description></item>
/// <item><description><c>I6</c>: NC equals Csiz and BPC equals the Ssiz depths of the first
/// codestream; an <c>ihdr</c> that contradicts it is not conforming (I.5.3.1). In a JPX file
/// BPC is the depth after any inverse multiple component or non-linearity transformation
/// (M.11.5.1), so it equals the Ssiz depth only when the codestream uses neither. Applies as
/// I2. Effect: none. The rule does not read a JP2 file's codestream header, so the box is read
/// as written.</description></item>
/// <item><description><c>I7</c>: C is 7 (I.5.3.1). Applies to the <c>jp2h</c> of a JP2 file.
/// For a JPX file Table M.19 of M.11.5.1 lists 0 to 9 and Table M.21 of the same clause gives
/// 7, so the held text contradicts itself and no row rests on either. Effect: none. C names
/// the compression, which gives no channel and no depth.</description></item>
/// <item><description><c>I8</c>: UnkC is 0 or 1 and IPR is 0 or 1 (I.5.3.1). Applies as I2.
/// Effect: none. Neither changes a channel or a depth.</description></item>
/// <item><description><c>I9</c>: HEIGHT and WIDTH are 1 to 4294967295 and equal Ysiz - YOsiz and
/// Xsiz - XOsiz of the codestream (I.5.3.1, Table I.5). Applies as I2. Effect: none. The rule
/// reads no image size.</description></item>
/// <item><description><strong>bpcc (I.5.3.2, M.11.5.2)</strong></description></item>
/// <item><description><c>B1</c>: the box follows <c>ihdr</c> (I.5.3.2). Applies as I2; in a
/// <c>jp2h</c> I1 already puts <c>ihdr</c> first, and M.11.6 gives a <c>jpch</c> no order.
/// Effect: none. The rule finds the box by its type.</description></item>
/// <item><description><c>B2</c>: at most one <c>bpcc</c> (I.5.3.2). Applies to <c>jp2h</c> only;
/// M.11.5.2 gives a <c>jpch</c> the structure of the box and no count, so a <c>jpch</c> holding
/// two is read from its first. Effect: <c>bpcc</c> untrusted, so the component depths are
/// unknown.</description></item>
/// <item><description><c>B3</c>: the box is absent when all components have one depth and sign,
/// that is when BPC is not 255 (I.5.3.2). Applies as I2. Effect: none. With a BPC other than 255
/// the depths are the BPC field's and the box is not read.</description></item>
/// <item><description><c>B4</c>: the contents are one byte for each of the NC components, so the
/// box is 8 + NC bytes long (I.5.3.2). Applies as I2. Effect: <c>bpcc</c> untrusted, so the
/// component depths are unknown.</description></item>
/// <item><description><c>B5</c>: each entry equals the Ssiz of its component in the first
/// codestream (I.5.3.2). Applies as I2. Effect: none, as I6.</description></item>
/// <item><description><c>B6</c>: when the codestream is not JPEG 2000, or uses neither the
/// multiple component nor the non-linearity extension, each entry matches the codestream's own
/// bits per component; otherwise it is the depth after the inverse transformation (M.11.5.2).
/// Applies as I2. Effect: none, as I6.</description></item>
/// <item><description><c>B7</c>: each entry has a depth of 1 to 38 in its low 7 bits, the top bit
/// being the sign; other values are reserved (I.5.3.2, Table I.8; Table M.20 for the BPC field
/// of <c>ihdr</c>). Applies as I2. Effect: none, as I4: a depth outside 1 to 38 is what test 5
/// reports.</description></item>
/// <item><description><strong>colr (I.5.3.3, M.11.7.2)</strong></description></item>
/// <item><description><c>K1</c>: the contents open with METH, PREC and APPROX, one byte each, and
/// METHDAT follows (I.5.3.3; Table M.24). Applies to the <c>colr</c> boxes of a <c>jp2h</c>, the
/// only ones the rule reads. Effect: a box of fewer than 3 bytes is not counted by tests 2
/// to 4.</description></item>
/// <item><description><c>K2</c>: METH is 1 to 4 in a JPX file, 1 and 2 being the JP2 methods;
/// other values are reserved, and a reader ignores the whole box (Table M.22, M.11.7.2). Applies
/// as K1. Effect: none. The rule counts every box of 3 bytes or more for test 2 and test 3 judges
/// its METH, as 19005-2 asks.</description></item>
/// <item><description><c>K3</c>: APPROX is 1 to 4 and other values are reserved (Table M.23);
/// 0 is illegal in a JPX file (M.11.7.2). Applies as K1. Effect: none. Test 2 counts the boxes
/// whose APPROX is 1, and no other value changes that count.</description></item>
/// <item><description><c>K4</c>: with METH 1 METHDAT is the 4-byte enumerated colour space, the
/// last field of a JP2 file's box (a JPX file's may be followed by the parameters of M.11.7.4);
/// with METH 2 it is the profile, also last, and there is no enumerated colour space (I.5.3.3).
/// Applies as K1. Effect: the rule reads the enumerated colour space from the 4 bytes after
/// APPROX when METH is 1 and never otherwise; a METH 1 box of fewer than 7 bytes has none, so
/// test 4 reports nothing for it, and bytes after the field are ignored.</description></item>
/// <item><description><c>K5</c>: in the first <c>colr</c> box of a JP2 file the enumerated colour
/// space is 16, 17 or 18 (I.5.3.3, Table I.10); a JPX file's boxes may also hold the values of
/// M.11.7.3.1 (Table M.25). Applies as K1. Effect: none. Test 4 asks about 19 and reads every
/// box.</description></item>
/// <item><description><strong>pclr (I.5.3.4)</strong></description></item>
/// <item><description><c>P1</c>: at most one <c>pclr</c> (I.5.3.4). Applies to <c>jp2h</c>
/// only; M.11.6 gives a <c>jpch</c> the structure of the box and no count, so a <c>jpch</c>
/// holding two is read from its first. Effect: <c>pclr</c> untrusted.</description></item>
/// <item><description><c>P2</c>: <c>pclr</c> is present exactly when <c>cmap</c> is
/// (I.5.3.4). Applies to <c>jp2h</c>. For a <c>jpch</c> the rule asks it of the pair it
/// reads, the <c>jpch</c> boxes replacing the <c>jp2h</c> ones one by one (M.5.2.1): a
/// reading, since M.11.6 gives only structure. Effect: the pair
/// untrusted.</description></item>
/// <item><description><c>P3</c>: the contents hold NE and NPC, and NE is 1 to 1024 (I.5.3.4,
/// Table I.12). Applies to <c>jp2h</c> and to <c>jpch</c> (M.11.6: the structure is that of
/// I.5.3.4). Effect: <c>pclr</c> untrusted.</description></item>
/// <item><description><c>P4</c>: NPC is 1 to 255 and the contents hold one B byte for each
/// column (I.5.3.4). Applies as P3. Effect: <c>pclr</c> untrusted.</description></item>
/// <item><description><c>P5</c>: the contents are 3 + NPC + NE × the sum of the columns'
/// depths each rounded up to whole bytes, that is NPC × NE values (I.5.3.4, Figure I.11).
/// Applies as P3. Effect: <c>pclr</c> untrusted.</description></item>
/// <item><description><c>P6</c>: each B has a depth of 1 to 38 in its low 7 bits, the top bit
/// being the sign; other values are reserved (Table I.13). Applies as P3. Effect: none, as
/// I4: a column depth outside 1 to 38 is a depth test 5 reports.</description></item>
/// <item><description><strong>cmap (I.5.3.5)</strong></description></item>
/// <item><description><c>C1</c>: at most one <c>cmap</c> (I.5.3.5). Applies to <c>jp2h</c>
/// only, as P1. Effect: <c>cmap</c> untrusted.</description></item>
/// <item><description><c>C2</c>: the contents are a whole number of 4-byte entries (I.5.3.5,
/// Figure I.12). Applies to <c>jp2h</c> and to <c>jpch</c> (M.11.6). Effect: <c>cmap</c>
/// untrusted.</description></item>
/// <item><description><c>C3</c>: every MTYP is 0 or 1; 2 to 255 are reserved (I.5.3.5).
/// Applies as C2. Effect: <c>cmap</c> untrusted.</description></item>
/// <item><description><c>C4</c>: PCOL is 0 when MTYP is 0 (I.5.3.5). Applies as C2. Effect:
/// <c>cmap</c> untrusted.</description></item>
/// <item><description><c>C5</c>: (a definition, not a shall) CMP is the index of the
/// component, so it is below NC (I.5.3.5). Applies as C2. Effect: <c>cmap</c> untrusted,
/// because a channel built from a component that does not exist has no depth to
/// take.</description></item>
/// <item><description><c>C6</c>: (a definition, not a shall) when MTYP is 1, PCOL is the
/// index of the palette column, so it is below NPC (I.5.3.5). Applies as C2. Effect:
/// <c>cmap</c> untrusted, as C5.</description></item>
/// <item><description><strong>cdef (I.5.3.6)</strong></description></item>
/// <item><description><c>D1</c>: at most one <c>cdef</c> (I.5.3.6). Applies to <c>jp2h</c>
/// only; M.11.7 and M.11.7.5 give a layer header's box the structure and the binary format
/// and no count, so a <c>jplh</c> holding two is read from its first. Effect: <c>cdef</c>
/// untrusted.</description></item>
/// <item><description><c>D2</c>: N is 1 to 65535 and the contents are 2 + 6 × N bytes
/// (I.5.3.6, Figure I.13, Table I.19). Applies to <c>jp2h</c> and to <c>jplh</c> (M.11.7,
/// M.11.7.5). Effect: <c>cdef</c> untrusted.</description></item>
/// <item><description><c>D3</c>: no description has a reserved type; Typ is 0, 1, 2 or 65535
/// (Table I.16). A description naming a channel the file does not have describes nothing and
/// is not asked. Applies to <c>jp2h</c> and <c>jplh</c>. Effect: <c>cdef</c>
/// untrusted.</description></item>
/// <item><description><c>D4</c>: no two channels have the same (type, association) pair,
/// except 65535 / 65535 (I.5.3.6); one channel may carry a pair twice. Applies as D3. Effect:
/// <c>cdef</c> untrusted.</description></item>
/// <item><description><c>D5</c>: a colour (association 1 to 65534) has at most one opacity
/// channel or one premultiplied-opacity channel, not both (I.5.3.6); one channel described
/// with both types for one colour counts as both. Applies as D3. Effect: <c>cdef</c>
/// untrusted.</description></item>
/// <item><description><c>D6</c>: a channel described as opacity (type 1) comes from an
/// unsigned component (Table I.16). Premultiplied opacity (type 2) is defined as type 1 with
/// the opacity multiplied into the colour channels, so the rule asks the same of it; that is a
/// reading, since the sentence stands in the type 1 row. For a palette channel the rule asks
/// the sign of the palette column, reading "the related palette component mapped to this
/// channel" in the type 1 row as speaking of the column; the index component's sign is not
/// asked. Not asked when the sign is unknown. Applies as D3. Effect: <c>cdef</c>
/// untrusted.</description></item>
/// <item><description><c>D7</c>: (a reading of "complete list" in I.5.3.6) every channel has
/// at least one description. Applies to <c>jp2h</c> and <c>jplh</c>. Effect: <c>cdef</c>
/// untrusted.</description></item>
/// <item><description><c>D8</c>: there is one channel definition for every colour the colour
/// specification requires (I.5.3.6). Applies to <c>jp2h</c> and <c>jplh</c>. Effect: none. A
/// box that lacks one still says which channels are colour, so test 1 counts that box's
/// colour channels, and an RGB file whose box marks two colour channels is
/// reported.</description></item>
/// <item><description><c>D9</c>: <c>cdef</c> does not exist when the codestream holds only
/// colour channels in colour order (I.5.3.6). Applies to <c>jp2h</c>. Effect: none. A box
/// that lists those channels marks every channel colour, which is what no box
/// means.</description></item>
/// <item><description><c>D10</c>: with a multiple component transformation in the codestream
/// the image is RGB, with R, G and B as channels 0, 1 and 2 (I.5.3.6). Applies to
/// <c>jp2h</c>. Effect: none. It relates the box to the codestream's COD marker, which the
/// rule does not read, so the box is read as written.</description></item>
/// <item><description><strong>opct (ISO/IEC 15444-2 M.11.7.6, held)</strong></description></item>
/// <item><description><c>O1</c>: a layer header holds zero or one <c>opct</c>. Applies to
/// <c>jplh</c>, the only place the box is found. Effect: <c>opct</c>
/// untrusted.</description></item>
/// <item><description><c>O2</c>: a layer header with an <c>opct</c> has no <c>cdef</c>.
/// Applies to <c>jplh</c>. Effect: the layer's definition untrusted.</description></item>
/// <item><description><c>O3</c>: Otyp is 0, 1 or 2; other values are reserved (Table M.33).
/// Applies to <c>jplh</c>. Effect: <c>opct</c> untrusted.</description></item>
/// <item><description><c>O4</c>: for Otyp 0 and 1 the contents are the Otyp byte alone (Table
/// M.33). The row for value 1 says "Otyp is 0" where it means 1, and Table M.34 states the
/// NCH condition the wrong way round; the rule reads both as the row for value 0 and Figure
/// M.22 do. Applies to <c>jplh</c>. Effect: <c>opct</c> untrusted.</description></item>
/// <item><description><c>O5</c>: for Otyp 2 the contents hold NCH, and NCH is the number of
/// channels of the layer (Table M.33). Applies to <c>jplh</c>. Effect: <c>opct</c>
/// untrusted.</description></item>
/// <item><description><c>O6</c>: for Otyp 2 the contents are 2 + the sum of the channels'
/// depths each rounded up to whole bytes (Table M.33, Figure M.22; Table M.34 has no PR
/// field). Not asked when a channel depth is unknown. Applies to <c>jplh</c>. Effect:
/// <c>opct</c> untrusted.</description></item>
/// <item><description><strong>creg (M.11.7.7, held)</strong></description></item>
/// <item><description><c>G1</c>: a layer header holds zero or one <c>creg</c>. Applies to
/// <c>jplh</c>, the only place the box is found. Effect: the layer's channels
/// unnumbered.</description></item>
/// <item><description><c>G2</c>: the contents are 4 + 6 × n bytes with n at least 1 (Table
/// M.35, Figure M.23, which opens with CDN0). Applies to <c>jplh</c>. Effect: the layer's
/// channels unnumbered.</description></item>
/// </list>
/// <para>
/// <strong>Scope.</strong> The rule reads the first compositing layer header (M.9.2.2, held).
/// A layer without a <c>creg</c> box is made of one codestream (M.11.7.7), and so is one
/// whose <c>creg</c> names exactly one; that is the baseline case, read like any other, with
/// or without a codestream header (<c>jpch</c>) box. The <c>jpch</c> box of that codestream
/// (numbered as M.11.6 numbers them) overrides the <c>jp2h</c> boxes <c>ihdr</c>,
/// <c>bpcc</c>, <c>pclr</c> and <c>cmap</c> one by one (M.5.2.1), except that a <c>bpcc</c>
/// goes with its <c>ihdr</c> (M.11.5.1), and the layer header's <c>cdef</c> or <c>opct</c>
/// overrides the <c>jp2h</c> definition (M.11.7). Two <c>bpcc</c>, <c>pclr</c>, <c>cmap</c> or
/// <c>cdef</c> boxes in one <c>jpch</c> or <c>jplh</c> are not counted, because no sentence read gives
/// that count outside <c>jp2h</c>; the first of each is read, and in a <c>jp2h</c> that a
/// <c>jpch</c> overrides the replaced boxes are not read at all. Rows D3 to D6 are asked of
/// every file. M.11.7.5 lets any channel have any colour or type in a JPX file that is not
/// readable by a JP2 reader, and in a codestream of a JPX file that such a reader will not
/// read. The rule does not follow that: it does not read the File Type box (rows F1 to F3) and
/// does not decide which codestream a JP2 reader reads. A JPX file that uses the freedom can
/// have its <c>cdef</c> left unread, which leaves findings out and adds none. A JPX baseline
/// file has none of these overrides (M.9.2.7), so reading them is what a reader of a file
/// outside that profile does, not a claim that such a file is baseline. A layer built from
/// several codestreams takes its channels from each in turn (M.5.1.2); this rule does not
/// number those, and reports no colour-channel finding for the file. A cross-reference box in
/// a header (M.5.2.2) and a colour group box (<c>cgrp</c>) in a layer header are not
/// followed.
/// </para>
/// <para>
/// <strong>§6.2.8.3-1 (colour channels):</strong>
/// The number of colour channels in the JPEG2000 data shall be 1, 3, or 4. A JP2 file counts them
/// as above; a raw codestream has no <c>cdef</c> box, so Csiz from the SIZ marker is the count.
/// </para>
/// <para>
/// <strong>§6.2.8.3-2 (APPROX field):</strong>
/// If the number of colour space specifications in the JPEG2000 data is greater than 1, there shall
/// be exactly one colour space specification that has the value 0x01 in the APPROX field.
/// Applies only to JP2 box files (a raw codestream has no <c>colr</c> boxes).
/// </para>
/// <para>
/// <strong>§6.2.8.3-3 (METH field):</strong>
/// The value of the METH entry in each <c>colr</c> box shall be 0x01, 0x02, or 0x03.
/// Applies only to JP2 box files.
/// </para>
/// <para>
/// <strong>§6.2.8.3-4 (CIEJab prohibited):</strong>
/// JPEG2000 enumerated colour space 19 (CIEJab) shall not be used (a <c>colr</c> box with
/// METH==1 and EnumCS==19 is forbidden). Applies only to JP2 box files.
/// </para>
/// <para>
/// <strong>§6.2.8.3-5 (bit depth):</strong>
/// The bit depth of the JPEG2000 data shall have a value in the range 1 to 38, and all colour
/// channels shall have the same bit depth. The range is checked on every component and every
/// numbered channel; the uniformity requirement is checked on the colour channels only, so an
/// opacity channel of another depth is not a finding. The sign bit is not part of the depth
/// (ISO/IEC 15444-1 Table A.11 keeps the two apart). If the <c>ihdr</c> BPC field is 0xFF, the
/// per-component bit depths are read from the <c>bpcc</c> box; for a raw codestream they come
/// from the Ssiz fields in SIZ.
/// </para>
/// <para>
/// <strong>Independent of the image dictionary:</strong> tests 2, 3 and 4 inspect the
/// <c>colr</c> boxes whether or not the image dictionary has a <c>ColorSpace</c> entry. The
/// clause conditions none of them on it (read on NEN Connect, paraphrased). The dictionary's
/// <c>ColorSpace</c> determines how a reader interprets the samples and the JPX data's own
/// specifications are then ignored (ISO 32000-2 7.4.9), but a conforming file still has to carry a
/// well-formed set of specifications.
/// </para>
/// <para>
/// <strong>Where veraPDF differs (1.30.2 and 1.30.4):</strong> its tests 1 and 5 count and compare
/// every channel, with or without a <c>cdef</c> box, so a grey plus opacity file, or an RGB file
/// whose opacity channel has another depth, fails there and passes here. Two colour channels
/// and an opacity channel fail test 1 here and pass there. Its tests 2, 3 and 4 do
/// not inspect the <c>colr</c> boxes when the image dictionary has a <c>ColorSpace</c> entry, so
/// the same file fails here and passes there. The parity tests name each case.
/// </para>
/// <para>
/// <strong>Scope of the images:</strong> JPXDecode image XObjects that page content draws via
/// <c>Do</c> (matching <see cref="ForbiddenXObjectRule"/>). An XObject present in resources but
/// never drawn is not checked, which matches veraPDF's content-usage scoping. One drawn inside a
/// form XObject is not checked either, and veraPDF 1.30.2 and 1.30.4 do refuse a violating one
/// there (#418).
/// </para>
/// <para>
/// <strong>Defensive operation:</strong> a truncated box header ends the walk of its header,
/// and an exception anywhere in the rule is caught and ends the scan; what was not read
/// produces no finding. A row that fails never stops tests 2 to 4. Findings are a report:
/// this rule refuses nothing.
/// </para>
/// <para>
/// <strong>Coverage:</strong> both JP2 box files (signature 00 00 00 0C 6A 50 20 20…) and raw
/// JPEG2000 codestreams (SOC marker FF 4F) are handled. For raw codestreams clauses -2, -3, and -4
/// do not apply (no <c>colr</c> boxes exist); -1 and -5 are fully checked via the SIZ marker.
/// </para>
/// <para>
/// Cites ISO 19005-2:2011 §6.2.8.3, ISO/IEC 15444-1 §I.5.2, I.5.3.1 to I.5.3.6 and Table A.11,
/// ISO/IEC 15444-2:2004 §M.5, M.6.1.3, M.8, M.9.2 and M.11, and ISO 32000-2 7.4.9. ISO 19005-2
/// and ISO/IEC 15444-1 are not held in the repository; they were read on NEN Connect and the
/// readings above are paraphrases.
/// </para>
/// </remarks>
internal sealed class Jpeg2000Rule : IConformanceRule
{
    // Primary rule id (the first of the five tests).
    public string RuleId => RuleId1;

    public string Clause => ClauseRef;

    private const string RuleId1 = "ISO19005-2:6.2.8.3-1";
    private const string RuleId2 = "ISO19005-2:6.2.8.3-2";
    private const string RuleId3 = "ISO19005-2:6.2.8.3-3";
    private const string RuleId4 = "ISO19005-2:6.2.8.3-4";
    private const string RuleId5 = "ISO19005-2:6.2.8.3-5";
    private const string ClauseRef = "ISO 19005-2:2011, 6.2.8.3";

    // JP2 box type codes (big-endian uint32 = 4 ASCII chars).
    private const uint BoxTypeJp2h = 0x6A703268u; // "jp2h"
    private const uint BoxTypeIhdr = 0x69686472u; // "ihdr"
    private const uint BoxTypeBpcc = 0x62706363u; // "bpcc"
    private const uint BoxTypeColr = 0x636F6C72u; // "colr"
    private const uint BoxTypeCdef = 0x63646566u; // "cdef"
    private const uint BoxTypePclr = 0x70636C72u; // "pclr"
    private const uint BoxTypeCmap = 0x636D6170u; // "cmap"
    private const uint BoxTypeJpch = 0x6A706368u; // "jpch"
    private const uint BoxTypeJplh = 0x6A706C68u; // "jplh"
    private const uint BoxTypeOpct = 0x6F706374u; // "opct"
    private const uint BoxTypeCreg = 0x63726567u; // "creg"

    // ihdr contents (ISO/IEC 15444-1 Table I.5): HEIGHT(4) WIDTH(4) NC(2) BPC(1) C(1) UnkC(1)
    // IPR(1).
    private const int IhdrSize = 14;
    private const int MaxComponents = 16384;

    // A cdef entry is Cn(2) Typ(2) Asoc(2); the box opens with a 2-byte entry count N.
    private const int CdefEntrySize = 6;
    private const ushort CdefTypeColour = 0;
    private const ushort CdefTypeOpacity = 1;
    private const ushort CdefTypePremultiplied = 2;
    private const ushort CdefTypeUnspecified = 65535;

    // A creg box is XS(2) YS(2), then CDN(2) XR(1) YR(1) XO(1) YO(1) for each codestream
    // (Table M.35).
    private const int CregHeaderSize = 4;
    private const int CregEntrySize = 6;

    // JPEG2000 SOC marker (start of codestream) and SIZ marker.
    private const ushort MarkerSOC = 0xFF4F;
    private const ushort MarkerSIZ = 0xFF51;

    // CIEJab enumerated colour space value (ISO 15444-1 Table I.11).
    private const uint EnumCsCieJab = 19;

    private static readonly PdfName _xobject = new("XObject");
    private static readonly PdfName _filter = new("Filter");
    private static readonly PdfName _jpxDecode = new("JPXDecode");

    public void Evaluate(PreflightContext context)
    {
        // Each image XObject object number is checked at most once even if referenced on
        // multiple pages. ALL per-document state is local to this method (thread safety).
        var checkedImages = new HashSet<int>();

        foreach (var page in context.EnumeratePages())
        {
            if (context.ResolveInherited(page, PdfName.Resources) is not PdfDictionary resources)
                continue;
            if (context.Resolve(resources.Get(_xobject)) is not PdfDictionary xobjects)
                continue;

            // Only check XObjects that are actually drawn (matches ForbiddenXObjectRule scoping).
            var drawn = ContentStreamUsage.Analyze(context, page).DrawnXObjects;

            foreach (var entry in xobjects.Entries)
            {
                if (!drawn.Contains(entry.Key.Value))
                    continue;

                // Deduplicate by indirect object number.
                if (entry.Value is PdfIndirectReference r && !checkedImages.Add(r.ObjectNumber))
                    continue;

                if (context.ResolveStream(entry.Value) is not { } stream)
                    continue;

                var subtype = (context.Resolve(stream.Dictionary.Get(PdfName.Subtype)) as PdfName)?.Value;
                if (subtype != "Image")
                    continue;

                if (!IsJpxDecodeImage(context, stream.Dictionary))
                    continue;

                // JPXDecode is an image filter this library never decodes further, so what this
                // rule wants is the RAW JP2 / JPEG2000 codestream bytes it parses itself — but,
                // on an encrypted document, DECRYPTED first. stream.RawBody is the verbatim file
                // bytes (ciphertext there) and must not be read directly; DecryptedRawBody is the
                // accessor for exactly this "raw but decrypted" case (unlike DecodeStream, which
                // returns null whenever an image filter is present). See the design notes on
                // ParsedStream.RawBody and PdfDocumentReader.DecryptedStreamView.
                var jp2Decoded = context.DecryptedRawBody(stream);
                if (jp2Decoded.IsEmpty)
                    continue;
                var jp2Bytes = jp2Decoded.Span;

                try
                {
                    CheckJp2Data(context, jp2Bytes);
                }
                catch
                {
                    // Any unhandled parse exception → silent no-op (defensive).
                }
            }
        }
    }

    // Returns true when the image XObject's /Filter is /JPXDecode (name or last element of array).
    private bool IsJpxDecodeImage(PreflightContext context, PdfDictionary imageDict)
    {
        var filterObj = context.Resolve(imageDict.Get(_filter));
        switch (filterObj)
        {
            case PdfName name:
                return name.Value == "JPXDecode";

            case PdfArray arr:
                // An array filter chain: the last element is the outermost compression.
                // JPXDecode is never used as an intermediate filter, so matching the last name suffices.
                if (arr.Count > 0 && context.Resolve(arr[arr.Count - 1]) is PdfName lastName)
                    return lastName.Value == "JPXDecode";
                return false;

            default:
                return false;
        }
    }

    // Parses the JP2 or raw-codestream bytes and emits findings for each violated clause.
    private void CheckJp2Data(PreflightContext context, ReadOnlySpan<byte> data)
    {
        if (data.Length < 2)
            return;

        // Detect format by first two bytes.
        var firstWord = (ushort)((data[0] << 8) | data[1]);
        if (firstWord == MarkerSOC)
        {
            // Raw JPEG2000 codestream — check clauses -1 and -5 via SIZ marker.
            CheckRawCodestream(context, data);
        }
        else if (data.Length >= 12 && IsJp2BoxFile(data))
        {
            // JP2 box file — parse jp2h superbox for ihdr, bpcc, colr boxes.
            CheckJp2BoxFile(context, data);
        }
        // Unknown format → silent skip (defensive; never a spurious finding).
    }

    // Checks for the JP2 signature box: LBox=12, TBox="jP  ", magic=0D 0A 87 0A.
    private static bool IsJp2BoxFile(ReadOnlySpan<byte> data)
    {
        if (data.Length < 12)
            return false;
        // TBox at offset 4: "jP  " = 6A 50 20 20
        if (data[4] != 0x6A || data[5] != 0x50 || data[6] != 0x20 || data[7] != 0x20)
            return false;
        // Magic payload: 0D 0A 87 0A
        return data[8] == 0x0D && data[9] == 0x0A && data[10] == 0x87 && data[11] == 0x0A;
    }

    // ── Raw codestream path ────────────────────────────────────────────────────────────────────────

    private void CheckRawCodestream(PreflightContext context, ReadOnlySpan<byte> data)
    {
        // Locate the SIZ marker (must immediately follow SOC per ISO 15444-1 §A.4).
        // SOC = FF 4F (2 bytes), then SIZ marker = FF 51.
        if (data.Length < 4)
            return;
        var marker = (ushort)((data[2] << 8) | data[3]);
        if (marker != MarkerSIZ)
            return;

        // SIZ segment: Lsiz(2) at offset 4; minimum Lsiz is 38 (no components).
        if (data.Length < 6)
            return;
        var lsiz = ReadUInt16(data, 4);
        if (lsiz < 38)
            return;

        // Segment payload starts at offset 4 (includes Lsiz itself). Total segment length = Lsiz.
        // End of SIZ segment = offset 4 + Lsiz.
        var segEnd = 4 + lsiz;
        if (data.Length < segEnd)
            return;

        // SIZ fields (offsets relative to start of SIZ segment payload, i.e. data[4..]):
        // Rsiz(2) Xsiz(4) Ysiz(4) XOsiz(4) YOsiz(4) XTsiz(4) YTsiz(4) XTOsiz(4) YTOsiz(4) Csiz(2)
        // = 2+4+4+4+4+4+4+4+4+2 = 36 bytes of fixed fields (after Lsiz).
        // So Csiz is at offset 4+2+36 = 42, i.e. data[4+2+34] = data[40].
        // Wait: Lsiz(2) is at data[4], Rsiz(2) at data[6], Xsiz(4) at data[8], Ysiz(4) at data[12],
        // XOsiz(4) at data[16], YOsiz(4) at data[20], XTsiz(4) at data[24], YTsiz(4) at data[28],
        // XTOsiz(4) at data[32], YTOsiz(4) at data[36], Csiz(2) at data[40].
        if (data.Length < 42)
            return;
        var csiz = ReadUInt16(data, 40); // number of components

        // §6.2.8.3-1: NC must be 1, 3, or 4.
        if (csiz is not (1 or 3 or 4))
        {
            context.Report(RuleId1, ClauseRef, PreflightSeverity.Error,
                $"The JPEG2000 codestream has {csiz} colour channel(s); the number shall be 1, 3, or 4.");
        }

        // Per-component Ssiz bytes start at data[42]: 3 bytes per component (Ssiz, XRsiz, YRsiz).
        var compBase = 42;
        var compBlockSize = 3;
        if (data.Length < compBase + csiz * compBlockSize)
            return;

        // §6.2.8.3-5: bit-depth in 1..38; all channels equal.
        int? firstBitDepth = null;
        var uniformBitDepths = true;
        var allInRange = true;

        for (var i = 0; i < csiz; i++)
        {
            var ssiz = data[compBase + i * compBlockSize];
            var bitDepth = (ssiz & 0x7F) + 1;
            if (bitDepth is < 1 or > 38)
                allInRange = false;
            if (firstBitDepth is null)
                firstBitDepth = bitDepth;
            else if (bitDepth != firstBitDepth.Value)
                uniformBitDepths = false;
        }

        if (!allInRange || !uniformBitDepths)
        {
            var msg = !allInRange
                ? "The bit depth of one or more JPEG2000 colour channels is outside the permitted range of 1 to 38."
                : "All colour channels in the JPEG2000 data shall have the same bit depth.";
            context.Report(RuleId5, ClauseRef, PreflightSeverity.Error, msg);
        }

        // Clauses -2, -3, -4 do not apply to raw codestreams (no colr boxes).
    }


    // ── JP2 box file path ──────────────────────────────────────────────────────────────────────────

    private void CheckJp2BoxFile(PreflightContext context, ReadOnlySpan<byte> data)
    {
        // Walk the top-level boxes for the first jp2h and the first jplh (the compositing layer a
        // reader renders, ISO/IEC 15444-2 M.9.2.2).
        var jp2hSlot = new BoxSlot();
        var jplhSlot = new BoxSlot();
        var pos = 0;
        while (pos < data.Length)
        {
            if (!ReadBoxHeader(data, pos, out var boxType, out var payloadOffset, out var boxEnd))
                break;

            if (boxType == BoxTypeJp2h)
                jp2hSlot.Add(payloadOffset, boxEnd);
            else if (boxType == BoxTypeJplh)
                jplhSlot.Add(payloadOffset, boxEnd);

            if (boxEnd <= pos)
                break; // safety: prevent infinite loop
            pos = boxEnd;
        }

        // No jp2h found → silent skip (defensive).
        if (jp2hSlot.Count == 0)
            return;

        var jp2h = ReadHeader(data, jp2hSlot.Start, jp2hSlot.End);
        var layer = jplhSlot.Count == 0 ? null : ReadHeader(data, jplhSlot.Start, jplhSlot.End);

        // The codestream the layer takes its channels from. Without a creg box the layer is one
        // codestream, the first (M.11.7.7, M.9.2.2); a creg box naming exactly one codestream names
        // that one. Anything else (rows G1 and G2 failing, or several codestreams) leaves the
        // channels unnumbered.
        var numberable = true;
        var codestream = 0;
        if (layer is { Creg.Count: > 0 })
        {
            var registration = layer.Creg.Slice(data);
            if (layer.Creg.Count > 1) // G1
                numberable = false;
            else if (registration.Length < CregHeaderSize + CregEntrySize
                || (registration.Length - CregHeaderSize) % CregEntrySize != 0) // G2
                numberable = false;
            else if ((registration.Length - CregHeaderSize) / CregEntrySize != 1)
                numberable = false;
            else
                codestream = ReadUInt16(registration, CregHeaderSize);
        }

        // That codestream's own header, when the file has one: it overrides the jp2h boxes one by
        // one (M.11.6, M.5.2.1).
        var header = numberable ? ReadCodestreamHeader(data, codestream) : null;

        // A bpcc box goes with the ihdr it explains (M.11.5.1: the superbox that holds the ihdr holds
        // it); without a jpch ihdr it is the jpch's or, failing that, the jp2h one.
        var ihdrFromJp2h = header is not { Ihdr.Count: > 0 };
        var ihdr = ihdrFromJp2h ? jp2h.Ihdr : header!.Ihdr;
        var bpcc = !ihdrFromJp2h ? header!.Bpcc : header is { Bpcc.Count: > 0 } ? header.Bpcc : jp2h.Bpcc;
        var bpccFromJp2h = ihdrFromJp2h && header is not { Bpcc.Count: > 0 };
        var pclrFromJp2h = header is not { Pclr.Count: > 0 };
        var cmapFromJp2h = header is not { Cmap.Count: > 0 };
        var pclr = pclrFromJp2h ? jp2h.Pclr : header!.Pclr;
        var cmap = cmapFromJp2h ? jp2h.Cmap : header!.Cmap;

        // The components: their number and depths, from ihdr and, when BPC is 0xFF, bpcc. Rows
        // I1 to I3 gate ihdr and rows B2 and B4 gate bpcc; a bpcc box that is not there or not
        // trusted leaves the depths unknown, which leaves test 5 nothing to check.
        var nc = 0;
        var bpcRaw = (byte)0;
        if (ihdr.Count > 0 && (!ihdrFromJp2h || jp2h.FirstChildType == BoxTypeIhdr)) // I1
        {
            var payload = ihdr.Slice(data);
            if (payload.Length == IhdrSize) // I2
            {
                var declared = ReadUInt16(payload, 8);
                if (declared is >= 1 and <= MaxComponents) // I3
                {
                    nc = declared;
                    bpcRaw = payload[10];
                }
            }
        }

        int[]? componentDepths = null;
        bool[]? componentSigned = null;
        if (nc > 0)
        {
            // B2: P1 and C1 count the boxes of a jp2h only, so a jpch holding two reads the first.
            var bpccBytes = bpcc.Count == 0 || (bpccFromJp2h && bpcc.Count > 1)
                ? ReadOnlySpan<byte>.Empty
                : bpcc.Slice(data);
            if (bpcRaw != 0xFF)
            {
                componentDepths = new int[nc];
                componentSigned = new bool[nc];
                Array.Fill(componentDepths, (bpcRaw & 0x7F) + 1);
                Array.Fill(componentSigned, (bpcRaw & 0x80) != 0);
            }
            else if (bpccBytes.Length == nc) // B4
            {
                componentDepths = new int[nc];
                componentSigned = new bool[nc];
                for (var i = 0; i < nc; i++)
                {
                    componentDepths[i] = (bpccBytes[i] & 0x7F) + 1;
                    componentSigned[i] = (bpccBytes[i] & 0x80) != 0;
                }
            }
        }

        // The channels, numbered as ISO/IEC 15444-2 M.5.1.2 numbers them, and the colour channels
        // among them. Either is null when a row fails, which leaves the tests that need it (-1 and
        // the uniformity half of -5) with nothing to report.
        ChannelSet? channels = null;
        int[]? colourChannels = null;
        if (nc > 0 && numberable)
        {
            channels = ResolveChannels(
                nc, componentDepths, componentSigned, pclr, cmap, pclrFromJp2h, cmapFromJp2h, data);
            if (channels is not null)
                colourChannels = ResolveColourChannels(channels, jp2h.Cdef, layer, data);
        }

        // §6.2.8.3-1: the number of colour channels must be 1, 3, or 4.
        if (colourChannels is not null && colourChannels.Length is not (1 or 3 or 4))
        {
            context.Report(RuleId1, ClauseRef, PreflightSeverity.Error,
                $"The JPEG2000 data has {colourChannels.Length} colour channel(s); the number shall be 1, 3, or 4.");
        }

        // §6.2.8.3-2: if more than one colr box, exactly one shall have APPROX==1.
        if (jp2h.Colr.Count > 1)
        {
            var approxOneCount = 0;
            foreach (var colr in jp2h.Colr)
                if (colr.Approx == 1)
                    approxOneCount++;
            if (approxOneCount != 1)
            {
                context.Report(RuleId2, ClauseRef, PreflightSeverity.Error,
                    $"The JPEG2000 data has {jp2h.Colr.Count} colour space specifications "
                    + $"but {approxOneCount} have APPROX=0x01; exactly one shall have APPROX=0x01.");
            }
        }

        // §6.2.8.3-3: every colr box METH must be 0x01, 0x02, or 0x03.
        foreach (var colr in jp2h.Colr)
        {
            if (colr.Meth is not (1 or 2 or 3))
            {
                context.Report(RuleId3, ClauseRef, PreflightSeverity.Error,
                    $"A 'colr' box in the JPEG2000 data has METH=0x{colr.Meth:X2}; "
                    + "the value shall be 0x01, 0x02, or 0x03.");
                break; // one finding per image for this clause
            }
        }

        // §6.2.8.3-4: JPEG2000 enumerated colour space 19 (CIEJab) shall not be used.
        foreach (var colr in jp2h.Colr)
        {
            if (colr.Meth == 1 && colr.EnumCs == EnumCsCieJab)
            {
                context.Report(RuleId4, ClauseRef, PreflightSeverity.Error,
                    "The JPEG2000 data uses enumerated colour space 19 (CIEJab), which is not permitted.");
                break; // one finding per image
            }
        }

        // §6.2.8.3-5: bit depths in range 1..38 and all colour channels equal. The range is checked
        // on every component and every numbered channel (a palette's index component has its own
        // depth, and so has each column); the uniformity requirement is on the colour channels
        // only, so an opacity channel of another depth is not a finding.
        var allInRange = true;
        foreach (var d in componentDepths ?? [])
            if (d is < 1 or > 38)
                allInRange = false;
        foreach (var d in channels?.Depths ?? [])
            if (d is < 1 or > 38)
                allInRange = false;

        var uniform = true;
        if (colourChannels is { Length: > 0 } && channels?.Depths is { } channelDepths)
        {
            var firstDepth = channelDepths[colourChannels[0]];
            foreach (var c in colourChannels)
                if (channelDepths[c] != firstDepth)
                    uniform = false;
        }

        if (!allInRange || !uniform)
        {
            var msg = !allInRange
                ? "The bit depth of one or more JPEG2000 channels is outside the permitted range of 1 to 38."
                : "All colour channels in the JPEG2000 data shall have the same bit depth.";
            context.Report(RuleId5, ClauseRef, PreflightSeverity.Error, msg);
        }
    }

    // The boxes of one header (a jp2h, jpch or jplh), by type: how many of each there were and
    // where the first one's contents lie, in the file's own offsets.
    private static Header ReadHeader(ReadOnlySpan<byte> data, int start, int end)
    {
        var header = new Header();
        var scope = data[..end];
        var pos = start;
        var first = true;
        while (pos < end)
        {
            if (!ReadBoxHeader(scope, pos, out var boxType, out var payloadOffset, out var boxEnd))
                break;

            if (first)
            {
                header.FirstChildType = boxType;
                first = false;
            }

            switch (boxType)
            {
                case BoxTypeIhdr:
                    header.Ihdr.Add(payloadOffset, boxEnd);
                    break;
                case BoxTypeBpcc:
                    header.Bpcc.Add(payloadOffset, boxEnd);
                    break;
                case BoxTypeCdef:
                    header.Cdef.Add(payloadOffset, boxEnd);
                    break;
                case BoxTypePclr:
                    header.Pclr.Add(payloadOffset, boxEnd);
                    break;
                case BoxTypeCmap:
                    header.Cmap.Add(payloadOffset, boxEnd);
                    break;
                case BoxTypeOpct:
                    header.Opct.Add(payloadOffset, boxEnd);
                    break;
                case BoxTypeCreg:
                    header.Creg.Add(payloadOffset, boxEnd);
                    break;
                case BoxTypeColr:
                    // colr payload: METH(1) PREC(1) APPROX(1) [EnumCS(4) | ICC...]
                    var payload = data[payloadOffset..boxEnd];
                    if (payload.Length >= 3)
                    {
                        uint? enumCs = null;
                        if (payload[0] == 1 && payload.Length >= 7)
                            enumCs = ReadUInt32(payload, 3);
                        header.Colr.Add(new ColrBox(payload[0], payload[2], enumCs));
                    }

                    break;
            }

            if (boxEnd <= pos)
                break;
            pos = boxEnd;
        }

        return header;
    }

    // The Codestream Header box of codestream `number` (M.11.6 numbers them by order in the file),
    // or null when the file has no such box.
    private static Header? ReadCodestreamHeader(ReadOnlySpan<byte> data, int number)
    {
        var seen = 0;
        var pos = 0;
        while (pos < data.Length)
        {
            if (!ReadBoxHeader(data, pos, out var boxType, out var payloadOffset, out var boxEnd))
                return null;

            if (boxType == BoxTypeJpch && seen++ == number)
                return ReadHeader(data, payloadOffset, boxEnd);

            if (boxEnd <= pos)
                return null;
            pos = boxEnd;
        }

        return null;
    }

    // Numbers the channels. Without a palette, channel i is component i. With one, the Component
    // Mapping box lists the channels: an entry is a component used directly or one column of the
    // palette, whose depth and sign are the column's own (ISO/IEC 15444-2 M.5.1.2). Rows P1 to P6
    // and C1 to C6 of the class remarks; null when one with the effect "untrusted" fails. P1 and C1
    // count the boxes of a jp2h only, so a jpch holding two reads the first.
    private static ChannelSet? ResolveChannels(
        int nc, int[]? componentDepths, bool[]? componentSigned, BoxSlot pclr, BoxSlot cmap,
        bool pclrFromJp2h, bool cmapFromJp2h, ReadOnlySpan<byte> data)
    {
        if ((pclrFromJp2h && pclr.Count > 1) || (cmapFromJp2h && cmap.Count > 1)) // P1, C1
            return null;
        if ((pclr.Count == 0) != (cmap.Count == 0)) // P2
            return null;
        if (pclr.Count == 0)
            return new ChannelSet(nc, componentDepths, componentSigned);

        // pclr: NE(2) NPC(1), one B byte per column (depth - 1, sign in the top bit), then the
        // values, entry by entry, each as wide as its column's depth rounded up to whole bytes.
        var palette = pclr.Slice(data);
        if (palette.Length < 3) // P3
            return null;
        int entries = ReadUInt16(palette, 0);
        if (entries is < 1 or > 1024) // P3
            return null;
        int columns = palette[2];
        if (columns == 0 || palette.Length < 3 + columns) // P4
            return null;
        long entryBytes = 0;
        for (var c = 0; c < columns; c++)
            entryBytes += ((palette[3 + c] & 0x7F) + 8) / 8;
        if (palette.Length != 3 + columns + entries * entryBytes) // P5
            return null;

        // cmap: one entry per channel, CMP(2) MTYP(1) PCOL(1); MTYP 0 uses the component directly,
        // 1 maps it through palette column PCOL.
        var mapping = cmap.Slice(data);
        if (mapping.Length % 4 != 0) // C2
            return null;

        var count = mapping.Length / 4;
        var depths = new int[count];
        var signed = new bool[count];
        var depthsKnown = true;
        for (var i = 0; i < count; i++)
        {
            int component = ReadUInt16(mapping, i * 4);
            int type = mapping[i * 4 + 2];
            int column = mapping[i * 4 + 3];
            if (type > 1) // C3
                return null;
            if (type == 0 && column != 0) // C4
                return null;
            if (component >= nc) // C5
                return null;
            if (type == 1)
            {
                if (column >= columns) // C6
                    return null;
                depths[i] = (palette[3 + column] & 0x7F) + 1;
                signed[i] = (palette[3 + column] & 0x80) != 0;
            }
            else if (componentDepths is null || componentSigned is null)
            {
                depthsKnown = false;
            }
            else
            {
                depths[i] = componentDepths[component];
                signed[i] = componentSigned[component];
            }
        }

        return new ChannelSet(count, depthsKnown ? depths : null, depthsKnown ? signed : null);
    }

    // The colour channels among the numbered channels, as channel indexes, or null when the
    // governing definition is untrusted. A compositing layer's Opacity box or channel definition
    // replaces the jp2h channel definition (ISO/IEC 15444-2 M.11.7); with neither, every channel is
    // colour. Rows D1 to D7 and O1 to O6 of the class remarks. D1 counts the boxes of a jp2h only,
    // so a layer header holding two cdef boxes reads the first.
    private static int[]? ResolveColourChannels(
        ChannelSet channels, BoxSlot jp2hCdef, Header? layer, ReadOnlySpan<byte> data)
    {
        if (layer is { Opct.Count: > 0 })
        {
            if (layer.Opct.Count > 1) // O1
                return null;
            if (layer.Cdef.Count > 0) // O2
                return null;
            return ReadOpacityColourChannels(layer.Opct.Slice(data), channels);
        }

        if (layer is { Cdef.Count: > 0 })
            return ReadCdefColourChannels(layer.Cdef.Slice(data), channels);

        if (jp2hCdef.Count > 1) // D1
            return null;
        return jp2hCdef.Count == 1
            ? ReadCdefColourChannels(jp2hCdef.Slice(data), channels)
            : AllChannels(channels.Count);
    }

    private static int[] AllChannels(int count)
    {
        var all = new int[count];
        for (var i = 0; i < count; i++)
            all[i] = i;
        return all;
    }

    // Opacity box (ISO/IEC 15444-2 M.11.7.6): Otyp 0 and 1 make the last channel (premultiplied)
    // opacity and the others colour; Otyp 2 is a chroma key over all channels, so all are colour.
    // A layer of one channel under Otyp 0 or 1 has no colour channel, which test 1 reports.
    private static int[]? ReadOpacityColourChannels(ReadOnlySpan<byte> payload, ChannelSet channels)
    {
        if (payload.Length == 0) // O3: no Otyp
            return null;
        switch (payload[0])
        {
            case 0 or 1:
                return payload.Length == 1 // O4
                    ? AllChannels(Math.Max(channels.Count - 1, 0))
                    : null;
            case 2:
                if (payload.Length < 2 || payload[1] != channels.Count) // O5
                    return null;
                if (channels.Depths is { } depths)
                {
                    long expected = 2;
                    foreach (var depth in depths)
                        expected += (depth + 7) / 8;
                    if (payload.Length != expected) // O6
                        return null;
                }

                return AllChannels(channels.Count);
            default: // O3
                return null;
        }
    }

    // Reads the colour channels from a cdef payload: N(2) then N entries of Cn(2) Typ(2) Asoc(2).
    // A channel is colour when any of its descriptions has Typ 0. A description naming a channel
    // the file does not have describes nothing and is skipped by every row below but D2. Rows D2
    // to D7 of the class remarks; null when one fails. D3 to D6 are asked of every file, including
    // a JPX file whose File Type box lists no "jp2 ", where M.11.7.5 frees the colour and type of a
    // channel (the class remarks name that as a limit).
    private static int[]? ReadCdefColourChannels(ReadOnlySpan<byte> payload, ChannelSet channels)
    {
        if (payload.Length < 2)
            return null;
        var declared = ReadUInt16(payload, 0);
        if (declared == 0 || 2L + (long)declared * CdefEntrySize != payload.Length) // D2
            return null;

        var described = new bool[channels.Count];
        var colour = new bool[channels.Count];
        var pairHolder = new Dictionary<uint, int>();
        var opacityHolder = new Dictionary<int, (int Channel, int Type)>();
        for (var i = 0; i < declared; i++)
        {
            var offset = 2 + i * CdefEntrySize;
            int channel = ReadUInt16(payload, offset);
            int type = ReadUInt16(payload, offset + 2);
            int association = ReadUInt16(payload, offset + 4);
            if (channel >= channels.Count)
                continue;
            if (type is > CdefTypePremultiplied and < CdefTypeUnspecified) // D3
                return null;

            described[channel] = true;
            if (type == CdefTypeColour)
                colour[channel] = true;

            // D4: one channel per (type, association) pair, apart from 65535 / 65535.
            if (!(type == CdefTypeUnspecified && association == CdefTypeUnspecified))
            {
                var pair = ((uint)type << 16) | (uint)association;
                if (pairHolder.TryGetValue(pair, out var holder) && holder != channel)
                    return null;
                pairHolder[pair] = channel;
            }

            if (type is not (CdefTypeOpacity or CdefTypePremultiplied))
                continue;

            // D5: one opacity channel for each colour, of one of the two types.
            if (association is >= 1 and <= 65534)
            {
                if (opacityHolder.TryGetValue(association, out var holder)
                    && (holder.Channel != channel || holder.Type != type))
                {
                    return null;
                }

                opacityHolder[association] = (channel, type);
            }

            // D6: opacity, plain or premultiplied, comes from an unsigned component.
            if (channels.Signed is { } signed && signed[channel])
                return null;
        }

        foreach (var d in described) // D7
            if (!d)
                return null;

        var result = new List<int>();
        for (var c = 0; c < colour.Length; c++)
            if (colour[c])
                result.Add(c);
        return [.. result];
    }

    // ── JP2 box parsing helpers ────────────────────────────────────────────────────────────────────

    // Reads a box header at offset `pos` in `data`. Returns false on truncation.
    // payloadOffset: data index where the box payload starts.
    // boxEnd: data index where this box ends (exclusive).
    private static bool ReadBoxHeader(
        ReadOnlySpan<byte> data, int pos,
        out uint boxType, out int payloadOffset, out int boxEnd)
    {
        boxType = 0;
        payloadOffset = pos;
        boxEnd = pos;

        if (pos + 8 > data.Length)
            return false;

        var lbox = ReadUInt32(data, pos);
        boxType = ReadUInt32(data, pos + 4);

        long totalLength;
        int headerLength;

        if (lbox == 0)
        {
            // Box extends to end of file.
            totalLength = data.Length - pos;
            headerLength = 8;
        }
        else if (lbox == 1)
        {
            // Extended 8-byte XLBox follows the 8-byte standard header.
            if (pos + 16 > data.Length)
                return false;
            var xlbox = ReadUInt64(data, pos + 8);
            if (xlbox > (ulong)(data.Length - pos))
                return false;
            totalLength = (long)xlbox;
            headerLength = 16;
        }
        else
        {
            // Standard: LBox includes the 8-byte header.
            if (lbox < 8)
                return false;
            totalLength = lbox;
            headerLength = 8;
        }

        if (totalLength > data.Length - pos)
            return false;

        payloadOffset = pos + headerLength;
        boxEnd = (int)(pos + totalLength);
        return true;
    }

    // ── Binary read helpers ────────────────────────────────────────────────────────────────────────

    private static uint ReadUInt32(ReadOnlySpan<byte> data, int offset)
        => (uint)((data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3]);

    private static ushort ReadUInt16(ReadOnlySpan<byte> data, int offset)
        => (ushort)((data[offset] << 8) | data[offset + 1]);

    private static ulong ReadUInt64(ReadOnlySpan<byte> data, int offset)
    {
        var hi = ReadUInt32(data, offset);
        var lo = ReadUInt32(data, offset + 4);
        return ((ulong)hi << 32) | lo;
    }


    // ── Data types ─────────────────────────────────────────────────────────────────────────────────

    // The place of one kind of box inside the file: how many boxes of the type a header held and
    // where the first one's contents lie. A span cannot be kept in a field, so the offsets are.
    private sealed class BoxSlot
    {
        public int Count { get; private set; }

        public int Start { get; private set; }

        public int End { get; private set; }

        public void Add(int start, int end)
        {
            if (Count++ == 0)
            {
                Start = start;
                End = end;
            }
        }

        public ReadOnlySpan<byte> Slice(ReadOnlySpan<byte> file) => file[Start..End];
    }

    // The boxes of one header that this rule reads, and the type of the header's first child box.
    private sealed class Header
    {
        public BoxSlot Ihdr { get; } = new();

        public BoxSlot Bpcc { get; } = new();

        public BoxSlot Cdef { get; } = new();

        public BoxSlot Pclr { get; } = new();

        public BoxSlot Cmap { get; } = new();

        public BoxSlot Opct { get; } = new();

        public BoxSlot Creg { get; } = new();

        public List<ColrBox> Colr { get; } = [];

        public uint FirstChildType { get; set; }
    }

    // The channels of the first layer: how many, and their depths and signs (null when a component
    // depth is unknown).
    private sealed class ChannelSet(int count, int[]? depths, bool[]? signed)
    {
        public int Count { get; } = count;

        public int[]? Depths { get; } = depths;

        public bool[]? Signed { get; } = signed;
    }

    private sealed class ColrBox(byte meth, byte approx, uint? enumCs)
    {
        public byte Meth { get; } = meth;
        public byte Approx { get; } = approx;
        public uint? EnumCs { get; } = enumCs;
    }
}
