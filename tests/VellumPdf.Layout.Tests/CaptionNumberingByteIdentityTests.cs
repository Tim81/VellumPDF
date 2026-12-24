// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A document that does not set <see cref="Document.CaptionNumbering"/> writes the bytes it wrote
/// before captions could be numbered (#301), and one that sets it writes the same bytes unless a
/// placement of its is counted. The documents are <see cref="CaptionR1Population"/>: each valid pair
/// of element and caption position in each context, under each claim, with and without heading
/// numbering, at two alignments and with a caption of one line and of several. A cell of the
/// population is recorded below as the SHA-256 of the results of its eight variants, taken from the
/// build before the numbering was added; a document that is refused records the exception type and
/// a hash of its message, so a changed refusal is a change too.
/// </summary>
public sealed class CaptionNumberingByteIdentityTests
{
    private static readonly Dictionary<string, string> Recorded = new(StringComparer.Ordinal)
    {
        // #587: the cells with an image in a tagged file were re-recorded; a Figure now has a Layout
        // BBox. With that switched off, this build gave the digests they replace.
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        // #588: tagged saves re-recorded below; a tagged line now ends its last word with a space.
        // #285: re-recorded; a table that a page end splits is one Table.
        ["img-flow|None"] = "70BB16A1417FFE37C369503AEDC18A42287CCA193E13A217F29A7345A63502A0",
        ["img-flow|PdfA2b"] = "7481A76DFC7824AEE4B581D0CD0A1AE7F2FD80006B0FB5326A842587524E775D",
        ["img-flow|PdfA2u"] = "8A09909241E021D0C73A8A28B52CDF9C3C2EDCA1B2E9C6C5974BF54C0A5FDAFB",
        ["img-flow|PdfA2a"] = "09FB216A832BC6C6ADD9928D7B315C175AECA8BA8197079D7BFE076DD3400C87",
        ["img-flow|PdfUA1"] = "5B9BE1D5D154C0065184F806E58711E6919E63727C64AD692067777383F9A812",
        ["tbl-before-flow|None"] = "779B47C373E23ADE189EA06CADF216999E24E8DEB431C99E6CAF1F9F4352D4CF",
        ["tbl-before-flow|PdfA2b"] = "8B0EA9FFFE055B5C71A555AB3F6775B187E65E688704F7174202C923D5F2A1BE",
        ["tbl-before-flow|PdfA2u"] = "8F21BFE8190C8F4A9C8433161DD55AE2E09F268C26D8FE155418A5D97BF984DB",
        ["tbl-before-flow|PdfA2a"] = "1BA8922183F5E49F735832AE0734385B3E80ADD19BEAFE2617D87C08BE072251",
        ["tbl-before-flow|PdfUA1"] = "BACF32C9CDBA36D91684BA75D5110B4535A2DF7149AA934203767B3581C529D6",
        ["tbl-after-flow|None"] = "2A4BB7B297D6C6A825CCF01DF96DF3E43A85AE04EAD3AC3D012A0EF48C6C8E9B",
        ["tbl-after-flow|PdfA2b"] = "60F5AF9DC09A925CBCA763A20BC8B11741CDC5A84F03266F80C22F6B187DC45A",
        ["tbl-after-flow|PdfA2u"] = "AEF7CE0D655B4E3FA2B8B894FC6E19519E4F2F6DF2F312758B66C2FDB725DC0E",
        ["tbl-after-flow|PdfA2a"] = "DB7DEBAD815E9FF8FCC1A7CEAA3F171F6D236E40226E62BB6D1DA59972FAB63E",
        ["tbl-after-flow|PdfUA1"] = "DB1E0E167187AFB622D53C329DDFB9349C410B28FCFC3A094A7F5BFECAE6FFF7",
        ["list-before-flow|None"] = "13DE4DE5A671503D1549182858C173931E7FECD67AE79ED99D22D9BCFB2CCBD0",
        ["list-before-flow|PdfA2b"] = "24555993FE3072B10C282B441288C77179F843B3417912EA90EA9C29DD5C3B6F",
        ["list-before-flow|PdfA2u"] = "DA7D567F78AFFB3059B03A30AAAA2B8C9E4A3E28160772421FED4F2239098778",
        ["list-before-flow|PdfA2a"] = "DE7E35451D464EB835D3E32EBCEBE0BB48DC4A5B5D1116F415CBCD9748938977",
        ["list-before-flow|PdfUA1"] = "AC60AFEA4254659BB7A92D12D5BED84112D4A361569F63A0D5AC3A23E176B58A",
        ["list-no-items|None"] = "58C7B9C30A99AE724ED14AC4AE4C4D5370446E1A1FC86D5AAD93E4DAB23A5E8C",
        ["list-no-items|PdfA2b"] = "9148B175249503E9C51839E6ED7FA44E58E7EE80C09437C65BF6415246C6A587",
        ["list-no-items|PdfA2u"] = "F072312DF1829F9365E402BCDD215468A923AC14F7742EF03BC470A55144380E",
        ["list-no-items|PdfA2a"] = "1D11652A6CC4C9C0454E45AD67809DD90E3897CCA68BB05D1633FD6070CDA0CC",
        ["list-no-items|PdfUA1"] = "7D262ECD2A6077FB18ECC673D93F6B491FBADE3A3EBF0881443EAEFD007E91F7",
        ["tbl-before-split|None"] = "DB7F7AB898ABE78D02B877F674038DDC65F8B82C2F245173770134F989BC2CE0",
        ["tbl-before-split|PdfA2b"] = "7AF23EFC8DFE6EEA70429C363878260DDAC1CF19235A739426C1B53D1A5BDB2A",
        ["tbl-before-split|PdfA2u"] = "4542C4992F4B9CD35AAD7FD4CA2C0E5937F47241B701CF748E4B34E71303EBE8",
        ["tbl-before-split|PdfA2a"] = "43E46C60094CC52DE78AFDDF5EA207EC30C805FECD3F2D3B5EB3579CCB6E6CF2",
        ["tbl-before-split|PdfUA1"] = "3EE61B7024EAFE1218A5B51672716270F81FD622373E503C23D2420745D17302",
        ["tbl-after-split|None"] = "E1EC707B0E8666CB9A4DAC3EE15BC8DAABF54ACE843019AA624F5B351FE4EE8F",
        ["tbl-after-split|PdfA2b"] = "1CA77AC4610FF2BC0532A837A4B3DA4CA3173F78B3757366FDE68912CACE1B22",
        ["tbl-after-split|PdfA2u"] = "575A88C5809A53CFB2DAA76765AE0043BF04E807F7CDC12D94AF1F9B6EB94DD5",
        ["tbl-after-split|PdfA2a"] = "D039A0753FC557F9DC599ACAC8E1025F7ABB65A3B8B6D8533BB0E153FD3E630E",
        ["tbl-after-split|PdfUA1"] = "D9FC42B9BE2DE00DE824BEDB831BC01FD3442C21704E90143EB62A00DDE79D81",
        ["list-split|None"] = "EA3CE370A8E9B7CB4BC398961AC255138B410F7AAA23D9574DCE9EEA2E9353AA",
        ["list-split|PdfA2b"] = "3EC9CC69E0FF0255A93BD4039D8A8A8CE2E4A11D51773C10F479A1F3886C0CD9",
        ["list-split|PdfA2u"] = "157A5055C2C24696F502B17BA51C3675F8DD304B12CEC0E6B1A7B3E7B04E6A62",
        ["list-split|PdfA2a"] = "0C94D4AE8359F5AC450C265CD6DC5A15198E5102AF1CC57CF3DD00F680E405A4",
        ["list-split|PdfUA1"] = "135897D4A94C9E31C01A150DE6DB138526962A80403265C6DDE59ABAF8434830",
        ["img-in-block|None"] = "9EC2698BFF9983DCFC67C8A0D4CA61C00E11A1FD7074B19382A23C9C67BE47E9",
        ["img-in-block|PdfA2b"] = "5A58B1EE810586B068F2445DFF4BBA1BA9B15D90FDAE4224608A4E28704BA282",
        ["img-in-block|PdfA2u"] = "75A337C234B7B4E8D0F7BEE977778DA0A6CAD8BAB624BE7CD4AF02C8B285802D",
        ["img-in-block|PdfA2a"] = "49B0A713ADA2D9D50A98B1FB98B76CF93F96124E1DF4583FFF66AC2AAE763FA0",
        ["img-in-block|PdfUA1"] = "095956D0547E2FCCCE6269DA282C92642DE01EFC292C4BA7F359854AFA027592",
        ["img-in-artifact-block|None"] = "7B35645A48DE2A86D47C970484A61CAF72FB244E373A9355928683A4921FC39C",
        ["img-in-artifact-block|PdfA2b"] = "5A58B1EE810586B068F2445DFF4BBA1BA9B15D90FDAE4224608A4E28704BA282",
        ["img-in-artifact-block|PdfA2u"] = "75A337C234B7B4E8D0F7BEE977778DA0A6CAD8BAB624BE7CD4AF02C8B285802D",
        ["img-in-artifact-block|PdfA2a"] = "7C0BCEE9D8FDA30BBA646B71867ADF76E5ECF724C0165C609830CB4E4BEDF304",
        ["img-in-artifact-block|PdfUA1"] = "271B12D446178470C09A0723943878ADD62A07F6C488C3295786FFDD20180E90",
        ["tbl-before-renderer|None"] = "779B47C373E23ADE189EA06CADF216999E24E8DEB431C99E6CAF1F9F4352D4CF",
        ["tbl-before-renderer|PdfA2b"] = "8B0EA9FFFE055B5C71A555AB3F6775B187E65E688704F7174202C923D5F2A1BE",
        ["tbl-before-renderer|PdfA2u"] = "8F21BFE8190C8F4A9C8433161DD55AE2E09F268C26D8FE155418A5D97BF984DB",
        ["tbl-before-renderer|PdfA2a"] = "1BA8922183F5E49F735832AE0734385B3E80ADD19BEAFE2617D87C08BE072251",
        ["tbl-before-renderer|PdfUA1"] = "BACF32C9CDBA36D91684BA75D5110B4535A2DF7149AA934203767B3581C529D6",
        ["tbl-after-renderer|None"] = "2A4BB7B297D6C6A825CCF01DF96DF3E43A85AE04EAD3AC3D012A0EF48C6C8E9B",
        ["tbl-after-renderer|PdfA2b"] = "60F5AF9DC09A925CBCA763A20BC8B11741CDC5A84F03266F80C22F6B187DC45A",
        ["tbl-after-renderer|PdfA2u"] = "AEF7CE0D655B4E3FA2B8B894FC6E19519E4F2F6DF2F312758B66C2FDB725DC0E",
        ["tbl-after-renderer|PdfA2a"] = "DB7DEBAD815E9FF8FCC1A7CEAA3F171F6D236E40226E62BB6D1DA59972FAB63E",
        ["tbl-after-renderer|PdfUA1"] = "DB1E0E167187AFB622D53C329DDFB9349C410B28FCFC3A094A7F5BFECAE6FFF7",
        ["list-renderer|None"] = "13DE4DE5A671503D1549182858C173931E7FECD67AE79ED99D22D9BCFB2CCBD0",
        ["list-renderer|PdfA2b"] = "24555993FE3072B10C282B441288C77179F843B3417912EA90EA9C29DD5C3B6F",
        ["list-renderer|PdfA2u"] = "DA7D567F78AFFB3059B03A30AAAA2B8C9E4A3E28160772421FED4F2239098778",
        ["list-renderer|PdfA2a"] = "DE7E35451D464EB835D3E32EBCEBE0BB48DC4A5B5D1116F415CBCD9748938977",
        ["list-renderer|PdfUA1"] = "AC60AFEA4254659BB7A92D12D5BED84112D4A361569F63A0D5AC3A23E176B58A",
        ["img-renderer|None"] = "70BB16A1417FFE37C369503AEDC18A42287CCA193E13A217F29A7345A63502A0",
        ["img-renderer|PdfA2b"] = "7481A76DFC7824AEE4B581D0CD0A1AE7F2FD80006B0FB5326A842587524E775D",
        ["img-renderer|PdfA2u"] = "8A09909241E021D0C73A8A28B52CDF9C3C2EDCA1B2E9C6C5974BF54C0A5FDAFB",
        ["img-renderer|PdfA2a"] = "09FB216A832BC6C6ADD9928D7B315C175AECA8BA8197079D7BFE076DD3400C87",
        ["img-renderer|PdfUA1"] = "5B9BE1D5D154C0065184F806E58711E6919E63727C64AD692067777383F9A812",
        ["tbl-before-start2|None"] = "995ACE61A50FA1D3218B20BA579E228FB195BD8F8011BA76995E54DFC5EE6241",
        ["tbl-before-start2|PdfA2b"] = "000E46FAB860E89C8A3EF299D25F1A6A47543E3E2ADC28B424E5019C139249C4",
        ["tbl-before-start2|PdfA2u"] = "D14470112D4A28489E104F224C3C2D77177F506B2A2D189E5E4B4DC594607390",
        ["tbl-before-start2|PdfA2a"] = "FEE4CBF2112670C58E2CA37BC9D42E5A24B007EC3CF4D9E9CF6D4849FA87CD6F",
        ["tbl-before-start2|PdfUA1"] = "4B22213AD3B3CE432819721BFE1D0F39F8FD1884666922E6DC65C013E85B811F",
        ["tbl-after-start2|None"] = "4CB9328CB2F3FDAADA70D4F1B31D30C4BE80F773F6FEFF8969CE35F7142BF346",
        ["tbl-after-start2|PdfA2b"] = "34A3B5530DD51FA734E4811CAFF8BC0F57279192E1532A90EE144C2701F15044",
        ["tbl-after-start2|PdfA2u"] = "13715EFFB390CA548642BD70489308C464D9E16B7E152E3015E8084B4CDC9C90",
        ["tbl-after-start2|PdfA2a"] = "74BC0BEF023A9F317B8EC928F927979EDDD5DE79EF4AE0FFA470F5296533DC2A",
        ["tbl-after-start2|PdfUA1"] = "8316D91AE76B688DCDB1071ABA089A4C3DB526C0325E88AF476180997CF71E08",
        ["list-start2|None"] = "6E6AC7D4CECFFB2C901B059D6C142FE6CD510210172FDFAC23C4E972FF7AF83B",
        ["list-start2|PdfA2b"] = "1F7D78C96E0E597555404458E9AB1CEFC2A5FE2CE30A5C1B732FB394F40C4455",
        ["list-start2|PdfA2u"] = "1446A82CB8888FBF4EC784829A7391DB859D41CD2016048FCC9795238635EDD3",
        ["list-start2|PdfA2a"] = "D38A214C8770A2278B315CBE1DCDBE4DCB56C3C34256601AFF4C10B2B8D364D1",
        ["list-start2|PdfUA1"] = "033C3FB33938FD29FBC4E4A6667900257460830A6D462425CE6ABC528A3E749B",
        ["tbl-before-handsplit|None"] = "F47ECEA9A4B6803FDF5A652E9699460DC9155192F1B0936B303494AFE1626311",
        ["tbl-before-handsplit|PdfA2b"] = "556D86230264539F09C3893A4025E8A58E4A7DCFEA2046646BF62B177DC30F04",
        ["tbl-before-handsplit|PdfA2u"] = "7E239F30E54497CF7E0DA46EA63A5A0F5E7BA0CB5D3E3899E7B771AC9FDA4BBA",
        ["tbl-before-handsplit|PdfA2a"] = "D3F969035D89658A44196F961D9084215EF3DAE8C3E2E188F2D342602A2BE2CF",
        ["tbl-before-handsplit|PdfUA1"] = "A8196CE23E5230FD81713ECCD8EF39133B8ACA9B6C4F6188CE0856EAB7019EDD",
        ["tbl-after-handsplit|None"] = "77BC563C33FEA7F69B9E56809C798F8D44F594FFB1923F1B4BB0264694FF681D",
        ["tbl-after-handsplit|PdfA2b"] = "9C7B2D9BBAA0FD632E458B1E0ECD4527572F3ECB7186B9789F5D8BEFE35AB24D",
        ["tbl-after-handsplit|PdfA2u"] = "0C1302BFBC9E28DE5D64ECB15AB27A1671B2F7487E9F9B5D558DC16B5419D3E1",
        ["tbl-after-handsplit|PdfA2a"] = "2DE8390993EB57EA232B790AC4843D0743BC38879C501F3583BBCF450ECE5E56",
        ["tbl-after-handsplit|PdfUA1"] = "42F0E6F4C3A891F2E9C404B480BAA8BCCA468A72D132AE9A2D77C2469C71FB21",
        ["list-handsplit|None"] = "050B460BE7AADC9B98383386C868DB752BA04D20A2C6453252DAA081F666506D",
        ["list-handsplit|PdfA2b"] = "E2D4F87A7A320CED6D26EE6F470D2D1858709E495314401EC0E81FDB4C5B012C",
        ["list-handsplit|PdfA2u"] = "C390C4969E09425C25F46634D1068D18A4A17290438F21853AB305B55091AE37",
        ["list-handsplit|PdfA2a"] = "F3CD2C3E66FB550EC59BD06AE15A937E8E330BDA3CBAE5FD0D26F21C78CFAB3E",
        ["list-handsplit|PdfUA1"] = "B695C523C5A7993F8FDB6D858B8E1170DB4650F2AAC2FD82007019F4FD95B789",
        ["img-null-style|None"] = "70BB16A1417FFE37C369503AEDC18A42287CCA193E13A217F29A7345A63502A0",
        ["img-null-style|PdfA2b"] = "7481A76DFC7824AEE4B581D0CD0A1AE7F2FD80006B0FB5326A842587524E775D",
        ["img-null-style|PdfA2u"] = "8A09909241E021D0C73A8A28B52CDF9C3C2EDCA1B2E9C6C5974BF54C0A5FDAFB",
        ["img-null-style|PdfA2a"] = "09FB216A832BC6C6ADD9928D7B315C175AECA8BA8197079D7BFE076DD3400C87",
        ["img-null-style|PdfUA1"] = "5B9BE1D5D154C0065184F806E58711E6919E63727C64AD692067777383F9A812",
        ["tbl-null-style|None"] = "779B47C373E23ADE189EA06CADF216999E24E8DEB431C99E6CAF1F9F4352D4CF",
        ["tbl-null-style|PdfA2b"] = "8B0EA9FFFE055B5C71A555AB3F6775B187E65E688704F7174202C923D5F2A1BE",
        ["tbl-null-style|PdfA2u"] = "8F21BFE8190C8F4A9C8433161DD55AE2E09F268C26D8FE155418A5D97BF984DB",
        ["tbl-null-style|PdfA2a"] = "1BA8922183F5E49F735832AE0734385B3E80ADD19BEAFE2617D87C08BE072251",
        ["tbl-null-style|PdfUA1"] = "BACF32C9CDBA36D91684BA75D5110B4535A2DF7149AA934203767B3581C529D6",
        ["list-null-style|None"] = "13DE4DE5A671503D1549182858C173931E7FECD67AE79ED99D22D9BCFB2CCBD0",
        ["list-null-style|PdfA2b"] = "24555993FE3072B10C282B441288C77179F843B3417912EA90EA9C29DD5C3B6F",
        ["list-null-style|PdfA2u"] = "DA7D567F78AFFB3059B03A30AAAA2B8C9E4A3E28160772421FED4F2239098778",
        ["list-null-style|PdfA2a"] = "DE7E35451D464EB835D3E32EBCEBE0BB48DC4A5B5D1116F415CBCD9748938977",
        ["list-null-style|PdfUA1"] = "AC60AFEA4254659BB7A92D12D5BED84112D4A361569F63A0D5AC3A23E176B58A",
        ["artifact-block-twice|None"] = "2937D4EA35D50F6896AF4522A3A0A197B90768837E30D10E37C14D92CE43A96A",
        ["artifact-block-twice|PdfA2b"] = "FFD8E146763B82DE05C61E88AD7B38216BFCD2D33ED10F47327DF6F6FA12A939",
        ["artifact-block-twice|PdfA2u"] = "8C43535087D1A9CDF7D7165F7DD1EBE37F9426F28CE1E8CE1BB8D15EAA122F61",
        ["artifact-block-twice|PdfA2a"] = "4BA2B5B314AEA62A02347865B36D3AE25DC1B5A278FDAC065B9AA66AE587316A",
        ["artifact-block-twice|PdfUA1"] = "EBC57186D5480E60F3C0F5F2238FDFE4EB3F2BE2C7206DEE3628B2F05B3F03EF",
        ["tbl-twice|None"] = "AE0472DE61F2702BA4FBBFE86AE4FEC9141557327CC9083865F664387C61E623",
        ["tbl-twice|PdfA2b"] = "370716C5DDF248CE4DEEB7B3575518A54541D4C697D7F6009129386DF3DC9676",
        ["tbl-twice|PdfA2u"] = "CF26A6705F4F3D5E17310C65EA35D965CC1463F05C520A93C439F532949021ED",
        ["tbl-twice|PdfA2a"] = "ABF21555DE9CC5D1D7E713074847626260841FF026B6374691D559AE55426A6F",
        ["tbl-twice|PdfUA1"] = "C98F74DA984661D9B06FB518014A54F719184EA27AF594802CFF8CF439AF612F",
        ["img-twice|None"] = "7EF4C73064E39084D4E70DB1CADA03EE58F89FDFAF558596F19662729CC17F13",
        ["img-twice|PdfA2b"] = "AE1CD1988738F7C19FA3FF000E6E4C2E98922D915FDF8E38F6BE0D2083B740FA",
        ["img-twice|PdfA2u"] = "AB51C4AF0FEFC6042E15A7AF13923B803B5DEC9F9947B9C62815A32A1E066F01",
        ["img-twice|PdfA2a"] = "203ABEFD62B0B6A789A67B1789DE5EE511AB9520F110B955C6A57FDEC640B900",
        ["img-twice|PdfUA1"] = "97671D1353FCAA6292A5B000808E59C3F01A1B2E1166CCF64CEC173F6DDC0093",
        ["one-caption-image-and-table|None"] = "1622CE544A2820E12203CCCA122F5B91C11DC2658EEF91DA26446C910B0BE89F",
        ["one-caption-image-and-table|PdfA2b"] = "B0E0D5E002F3D1F5ABBB49F0BF9804B0E8FC0EE3BB21433CA88229FBD1A47AAF",
        ["one-caption-image-and-table|PdfA2u"] = "19592B621E4319EF5FE607E8928A619E9F39B8329F0ACE1486AAB39FAA2880EB",
        ["one-caption-image-and-table|PdfA2a"] = "D41FDB665BA825203551DC3C577B21FEF74D41AB850FB8F29CEDC4FB07DAA734",
        ["one-caption-image-and-table|PdfUA1"] = "B445AB9DD9F94CE8EAA0A6C87E9B03F43D32E598F2CC53472ADD32D4CD0CEC0C",
        ["one-caption-two-tables|None"] = "AE0472DE61F2702BA4FBBFE86AE4FEC9141557327CC9083865F664387C61E623",
        ["one-caption-two-tables|PdfA2b"] = "370716C5DDF248CE4DEEB7B3575518A54541D4C697D7F6009129386DF3DC9676",
        ["one-caption-two-tables|PdfA2u"] = "CF26A6705F4F3D5E17310C65EA35D965CC1463F05C520A93C439F532949021ED",
        ["one-caption-two-tables|PdfA2a"] = "ABF21555DE9CC5D1D7E713074847626260841FF026B6374691D559AE55426A6F",
        ["one-caption-two-tables|PdfUA1"] = "C98F74DA984661D9B06FB518014A54F719184EA27AF594802CFF8CF439AF612F",
        ["img-flow-and-artifact-block|None"] = "16288D286E3373DF8846719A17BC9E3C38B2971A87192E827EA236E0E54D19F9",
        ["img-flow-and-artifact-block|PdfA2b"] = "9E467FFE669202EB73793CFBBAF2EA8BD504E97BA50B99B1B0926DE61CA630DF",
        ["img-flow-and-artifact-block|PdfA2u"] = "7B7DD2DBE2445ED2924A907CD091D17422F842DE5468D2826D12F0AE355EC3B6",
        ["img-flow-and-artifact-block|PdfA2a"] = "44F86BAE475D26ABE01C9649E0BC3CE50256B7F520350A44B5675B8A4BEF7E85",
        ["img-flow-and-artifact-block|PdfUA1"] = "3C9266B95E17C408AB3CF7FA548CA72C28524505FC1E4AA449BEECC03684F396",
        ["caption-run-anchor|None"] = "B8DAB2120BA19797BCF9DD5D7FB6A67D98CEFB53832148EACA763ED946373191",
        ["caption-run-anchor|PdfA2b"] = "09B48660E9F06CE35E18CD8535EF554D505CF4A17E5473B079BAADFB1090BFE8",
        ["caption-run-anchor|PdfA2u"] = "66D4923D1A5DDD4471FAD5AE9C45DAE252998D9975E5E0BFAAE0991BDFF85B13",
        ["caption-run-anchor|PdfA2a"] = "1D5D518879E78F1461B14EB4394784C0A8E750F5A3D9415AAA8696EE17833521",
        ["caption-run-anchor|PdfUA1"] = "71A74FB25ABC72FB921EBEDE5555F349698D0EA8A06B3583B4B1BD5E044E3912",
        ["caption-page-reference|None"] = "B7B05D478D130FC0D4EA25672698A391BE534849E043FA11B4B061477E148037",
        ["caption-page-reference|PdfA2b"] = "901068F1E5852D36FC4E139E3E15B8A0554C8DF05627CF92A041A44FEA2127FF",
        ["caption-page-reference|PdfA2u"] = "048DEF03830C3F068F29C152F8BCE38A770493B165C149796E5D7B19C28413EB",
        ["caption-page-reference|PdfA2a"] = "09D4173E33B7A8F4602CB2E1433376E3779E18083CF10B822266FED7DC12710A",
        // #550 and #587: re-recorded for a tagged link and a Figure BBox; without the box, main's value.
        ["caption-page-reference|PdfUA1"] = "B3313A1B1A7F41938C70796A2CA0026392E45288EC9B1502D99989C28E72A574",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["caption-heading-reference|None"] = "CFFCD6B2CEE056B326B3CFF2EA36CCB55EFC4A9F08897A634B063FD387FEBD5B",
        ["caption-heading-reference|PdfA2b"] = "03FEB9BFBBCEC8BE655B4649C354F27B1AAC8105EC8470B5E47F9A8047BCDED5",
        ["caption-heading-reference|PdfA2u"] = "6B88EB4AE6D5F64D691A7C945609C03A1023CCBF5E105F55B7B724518A3C938A",
        ["caption-heading-reference|PdfA2a"] = "3C819171521830F43D763FD0E8DF5607D0FBD9F4EC60B1022AFA658C69B755A3",
        // #550 and #587: re-recorded for a tagged link and a Figure BBox; without the box, main's value.
        ["caption-heading-reference|PdfUA1"] = "F362C8812FE796AEB55C0E46505CB85C966C13DE460CD87D1AF82301BD48A5A9",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["tbl-before-wrapper|None"] = "779B47C373E23ADE189EA06CADF216999E24E8DEB431C99E6CAF1F9F4352D4CF",
        ["tbl-before-wrapper|PdfA2b"] = "8B0EA9FFFE055B5C71A555AB3F6775B187E65E688704F7174202C923D5F2A1BE",
        ["tbl-before-wrapper|PdfA2u"] = "8F21BFE8190C8F4A9C8433161DD55AE2E09F268C26D8FE155418A5D97BF984DB",
        ["tbl-before-wrapper|PdfA2a"] = "1BA8922183F5E49F735832AE0734385B3E80ADD19BEAFE2617D87C08BE072251",
        ["tbl-before-wrapper|PdfUA1"] = "BACF32C9CDBA36D91684BA75D5110B4535A2DF7149AA934203767B3581C529D6",
        ["tbl-in-flow-and-wrapper|None"] = "AE0472DE61F2702BA4FBBFE86AE4FEC9141557327CC9083865F664387C61E623",
        ["tbl-in-flow-and-wrapper|PdfA2b"] = "370716C5DDF248CE4DEEB7B3575518A54541D4C697D7F6009129386DF3DC9676",
        ["tbl-in-flow-and-wrapper|PdfA2u"] = "CF26A6705F4F3D5E17310C65EA35D965CC1463F05C520A93C439F532949021ED",
        ["tbl-in-flow-and-wrapper|PdfA2a"] = "ABF21555DE9CC5D1D7E713074847626260841FF026B6374691D559AE55426A6F",
        ["tbl-in-flow-and-wrapper|PdfUA1"] = "C98F74DA984661D9B06FB518014A54F719184EA27AF594802CFF8CF439AF612F",
        ["ref-heading-paragraph|None"] = "D00331D824EE3B73EC92116C20463986BA76837D003A3405661A92B8F474FB39",
        ["ref-heading-paragraph|PdfA2b"] = "B5916BD3CAAA55CF634CC812FD11365B99D9E41CCE9D251EE3E1D2899BBCAAB3",
        ["ref-heading-paragraph|PdfA2u"] = "2AE3336539B5CB5873752FB1A91E80F2EE7BC6AA87BDAB3C339981DED8F0DB1A",
        ["ref-heading-paragraph|PdfA2a"] = "976342FEF6A41F9FBD451FE09F6330C1A50CCFE6D2E33FF4F8A8C1B13147EB81",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-paragraph|PdfUA1"] = "F851DE8BD9AC71403A5E539F9FDA66775B118ED878D793AF006D539A67F6107B",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-heading-title|None"] = "416FC6414F7BBB7792315D583B63C3D1425D719EEA7A31A7E546DEFB6862CD6C",
        ["ref-heading-title|PdfA2b"] = "04748DFABEA6A5E7F432F2C8123A2B9468E91900565DD70C59FEFA22AB88ADA4",
        ["ref-heading-title|PdfA2u"] = "36226BAC3A61C6B5041BBCB9CAA4CD5D61F34F1AF58685B963064D7D878F87B8",
        ["ref-heading-title|PdfA2a"] = "09E829D38F8F89C7B525D7DD987CF27B3A6E795BB9B333F19A2D010742A1BBD2",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-title|PdfUA1"] = "2A6793C533239114F4F5786D9114AE0DEB27881D9E7FEA01B6F1F8EF25276554",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-heading-table-cell|None"] = "22286E6240AE68A47E3F77123CB44D11220F6F64A21F41D1B5AE363E6C005346",
        ["ref-heading-table-cell|PdfA2b"] = "8604EADC68161D0C5A035DECFBCBDA979B47EF9B365D3FFA940F3E9FE201C55A",
        ["ref-heading-table-cell|PdfA2u"] = "A2584D94C6DB7D04E8228092EE287BCAD10DBCCBF242BD29B44D0DD54FC35944",
        // #588: re-recorded; a word at the end of a line in a table cell ends with a space.
        ["ref-heading-table-cell|PdfA2a"] = "884768CD98F1914FFD1B0FF3D4DE56840CC70BDE749658FCABD9F05523FE1AC9",
        // #550: re-recorded; under PDF/UA-1 a heading reference in a table cell now saves as a tagged link,
        // where main refused the document.
        // #588: re-recorded; a word at the end of a line in a table cell ends with a space.
        ["ref-heading-table-cell|PdfUA1"] = "8D6EE643A2C073FF51C113EF9699CE927680EC000D54D6A54BCF36E59CA89A61",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-heading-list-item|None"] = "3809A69CE992BC5C0D9E42349E60D45BD918422452B3C253113AF046ED2F18AD",
        ["ref-heading-list-item|PdfA2b"] = "C64234A9C4406341FDF73B4CB69318250B95EF2FD402EC50C9F9D9D679D90129",
        ["ref-heading-list-item|PdfA2u"] = "07A62A6FFFDBE3BE4108192570B61BBC46A12A674E20A31A3ABCA18B24BFE602",
        ["ref-heading-list-item|PdfA2a"] = "D86D278A0C8522375C4682CBDCA472D2BD61982EE219CC662EFF07C1D2A97F3F",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-list-item|PdfUA1"] = "20A03B8A2E3E45AD64B4579763CD55815DA1A6C86C7D8C7D5F73F1EBEA811A23",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-heading-in-block|None"] = "8802DE4A261BE68BD98CADC03F6F28A2361CE448E51EF7C794C8C9BFAE66B92F",
        ["ref-heading-in-block|PdfA2b"] = "3007C17BEE0D27625329EE7F579BECCB5590CE27004F140D438BE904EA9B67DF",
        ["ref-heading-in-block|PdfA2u"] = "A7A6B54619A67F8C0F20ADDA02524A6EE653821F9DEAC81D170D6EE14E25EDBE",
        ["ref-heading-in-block|PdfA2a"] = "D99C8BF763FB05FC64AC57216C081786D34AEE092C030507E9F21590A2DE03D1",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-in-block|PdfUA1"] = "7C2271E835802D524E5A5FD003586335CDA02728D07641989F846B3A8CF028C2",
        ["ref-heading-in-heading|None"] = "CEBF26BE33D14F5EFC1F87B6013C6F3F9D971215AD3EE568DBC13D1CBD6C3C62",
        ["ref-heading-in-heading|PdfA2b"] = "CEBF26BE33D14F5EFC1F87B6013C6F3F9D971215AD3EE568DBC13D1CBD6C3C62",
        ["ref-heading-in-heading|PdfA2u"] = "CEBF26BE33D14F5EFC1F87B6013C6F3F9D971215AD3EE568DBC13D1CBD6C3C62",
        ["ref-heading-in-heading|PdfA2a"] = "CEBF26BE33D14F5EFC1F87B6013C6F3F9D971215AD3EE568DBC13D1CBD6C3C62",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-in-heading|PdfUA1"] = "CEBF26BE33D14F5EFC1F87B6013C6F3F9D971215AD3EE568DBC13D1CBD6C3C62",
        ["ref-heading-unnumbered|None"] = "977457C936F12EF37232F356A006305FC82F085C40755C2344EC7E8AAFE6F4D2",
        ["ref-heading-unnumbered|PdfA2b"] = "977457C936F12EF37232F356A006305FC82F085C40755C2344EC7E8AAFE6F4D2",
        ["ref-heading-unnumbered|PdfA2u"] = "977457C936F12EF37232F356A006305FC82F085C40755C2344EC7E8AAFE6F4D2",
        ["ref-heading-unnumbered|PdfA2a"] = "977457C936F12EF37232F356A006305FC82F085C40755C2344EC7E8AAFE6F4D2",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-unnumbered|PdfUA1"] = "977457C936F12EF37232F356A006305FC82F085C40755C2344EC7E8AAFE6F4D2",
        ["ref-heading-unknown|None"] = "4CB99612593DCFDB714B2DFBDACC353627219810121D321837D79B2EE2B11322",
        ["ref-heading-unknown|PdfA2b"] = "4CB99612593DCFDB714B2DFBDACC353627219810121D321837D79B2EE2B11322",
        ["ref-heading-unknown|PdfA2u"] = "4CB99612593DCFDB714B2DFBDACC353627219810121D321837D79B2EE2B11322",
        ["ref-heading-unknown|PdfA2a"] = "4CB99612593DCFDB714B2DFBDACC353627219810121D321837D79B2EE2B11322",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-unknown|PdfUA1"] = "4CB99612593DCFDB714B2DFBDACC353627219810121D321837D79B2EE2B11322",
        ["ref-heading-on-paragraph|None"] = "40F4AC86B87E43D7F7555B9389DD7A549B526C79A8CBFA2D8A7E843A990D1C28",
        ["ref-heading-on-paragraph|PdfA2b"] = "40F4AC86B87E43D7F7555B9389DD7A549B526C79A8CBFA2D8A7E843A990D1C28",
        ["ref-heading-on-paragraph|PdfA2u"] = "40F4AC86B87E43D7F7555B9389DD7A549B526C79A8CBFA2D8A7E843A990D1C28",
        ["ref-heading-on-paragraph|PdfA2a"] = "40F4AC86B87E43D7F7555B9389DD7A549B526C79A8CBFA2D8A7E843A990D1C28",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-on-paragraph|PdfUA1"] = "40F4AC86B87E43D7F7555B9389DD7A549B526C79A8CBFA2D8A7E843A990D1C28",
        ["ref-heading-on-captioned-table|None"] = "ED145DB5317860414190E1149A6A7B319C3B10507786AFE766BDE5BAFC82A09C",
        ["ref-heading-on-captioned-table|PdfA2b"] = "ED145DB5317860414190E1149A6A7B319C3B10507786AFE766BDE5BAFC82A09C",
        ["ref-heading-on-captioned-table|PdfA2u"] = "ED145DB5317860414190E1149A6A7B319C3B10507786AFE766BDE5BAFC82A09C",
        ["ref-heading-on-captioned-table|PdfA2a"] = "ED145DB5317860414190E1149A6A7B319C3B10507786AFE766BDE5BAFC82A09C",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-on-captioned-table|PdfUA1"] = "ED145DB5317860414190E1149A6A7B319C3B10507786AFE766BDE5BAFC82A09C",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-page-paragraph|None"] = "4920A832526ABF2B80398BBF2069A9821C7DC55912AB0B1265D6D4AD1FCDEEDB",
        ["ref-page-paragraph|PdfA2b"] = "0BFAB7BB2381F2975BD07D5E926C2AD73E4BB025D476A7E749E9F49F8940C655",
        ["ref-page-paragraph|PdfA2u"] = "F3478F6EDBD8B6C26A17666C196222D89FA7E1CF686CDC4BFCBFCDA620698B49",
        ["ref-page-paragraph|PdfA2a"] = "445ACB6DC7B84F3DD4E10441D0487B8888E4C0E08E967F19B185595A3128F03A",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-page-paragraph|PdfUA1"] = "72C49445FCBFD614E8A2A600F559265E615D1BBFC324AD64C727E84864E2C674",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-page-captioned-table|None"] = "DD1ADDCACEAAFA8A3FE3B599610DF5AAE2DFFC69D9B512C5995C127550E8CE4C",
        ["ref-page-captioned-table|PdfA2b"] = "620CB57FCFC17364DA02A64A55427E65C55C72DB562FCC4C6CCB581919263037",
        ["ref-page-captioned-table|PdfA2u"] = "E9E4DDC44E310457F3253033EF351269AD0AD29B178B68793A434F30F35C6179",
        ["ref-page-captioned-table|PdfA2a"] = "AC46A923EF5405CEAB247760C49631C23F54D0100F15BEAA5DAA3B860A2402E1",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-page-captioned-table|PdfUA1"] = "E573E1E2FC53373A89FF2B0A7E6DE2A2D0F92ED922DAE4BAB838D0532DB049A2",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-page-captioned-image|None"] = "75E4947AA629A8A02C084A7512C3EAF2E31A9512A53BB56B2E60167A6F0F117E",
        ["ref-page-captioned-image|PdfA2b"] = "6A43B648099F4733E588AA1507EC47F1CE913DBE86461FC223F46D6C0FD00325",
        ["ref-page-captioned-image|PdfA2u"] = "2E94B85E710375833B0DDF4EDAF337665FFEE48B690DE02E538D22B8D27D8BD6",
        ["ref-page-captioned-image|PdfA2a"] = "1DDCEAB6BA924D0D18AB70F797FC046D16AFCD3F5815B689066FDC873F54A11D",
        // #550 and #587: re-recorded for a tagged link and a Figure BBox; without the box, main's value.
        ["ref-page-captioned-image|PdfUA1"] = "3C5FA653D909A835A013FBE14721C0A4E2CF3503C2C0BF85E1EFE807DB3C1ABD",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-page-captioned-list|None"] = "26E4A6EDCE0071431A2A2956018DC5EB71574AF783D330EA7728B2249023BFB9",
        ["ref-page-captioned-list|PdfA2b"] = "B111D34F3661173CCA6FF3CCABB77FDF3AB7A2C917E02964C60F277E9BEA72D5",
        ["ref-page-captioned-list|PdfA2u"] = "DDABC0E9EE7D46ACBCC673F061C0A0CA90AE75C5F3A2FEADA8A5FF1473D9720A",
        ["ref-page-captioned-list|PdfA2a"] = "5993FD043A326B5ED8CC9EBD2B3DB85CE07E6BAF6BF43D58E135D22A33216556",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-page-captioned-list|PdfUA1"] = "06F509C5F3765B91F60EA07B4402BEC26093C0D4659A541112E38958ABA6BAD3",
        ["ref-page-unknown|None"] = "FA815EE9C42D9FFBED6738B69D957A3C1BB618FFD7D790BDD67A2EE362E4D0B6",
        ["ref-page-unknown|PdfA2b"] = "FA815EE9C42D9FFBED6738B69D957A3C1BB618FFD7D790BDD67A2EE362E4D0B6",
        ["ref-page-unknown|PdfA2u"] = "FA815EE9C42D9FFBED6738B69D957A3C1BB618FFD7D790BDD67A2EE362E4D0B6",
        ["ref-page-unknown|PdfA2a"] = "FA815EE9C42D9FFBED6738B69D957A3C1BB618FFD7D790BDD67A2EE362E4D0B6",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-page-unknown|PdfUA1"] = "FA815EE9C42D9FFBED6738B69D957A3C1BB618FFD7D790BDD67A2EE362E4D0B6",
    };

    public static TheoryData<string> Cells() => [.. CaptionR1Population.Keys()];

    [Fact]
    public void TheRecordedPopulationIsTheGeneratedOne() =>
        Assert.Equal(Recorded.Keys.Order(StringComparer.Ordinal), CaptionR1Population.Keys().Order(StringComparer.Ordinal));

    [Theory]
    [MemberData(nameof(Cells))]
    public void ADocumentWithoutCaptionNumbering_writesTheBytesItWroteBefore(string key)
    {
        var actual = CaptionR1Population.Outcome(key);
        Assert.True(Recorded[key] == actual, $"{key}: the cell hashes to {actual}, recorded {Recorded[key]}");
    }

    // Documents the numbering refuses: one Caption that two elements or two drawing placements reach.
    private static readonly string[] Shared =
    [
        "tbl-twice", "img-twice", "one-caption-image-and-table", "one-caption-two-tables",
        "img-flow-and-artifact-block", "tbl-after-handsplit",
    ];

    // A counted caption whose first run has no style is refused too.
    private static readonly string[] NullStyle = ["img-null-style", "tbl-null-style", "list-null-style"];

    // Documents with no counted placement: the numbering changes no byte of them.
    private static readonly string[] NothingCounted =
    [
        "img-in-artifact-block", "tbl-before-start2", "list-start2", "artifact-block-twice", "tbl-before-wrapper",
        "ref-heading-paragraph", "ref-heading-title", "ref-heading-table-cell", "ref-heading-list-item",
        "ref-heading-in-block", "ref-heading-in-heading", "ref-heading-unnumbered", "ref-heading-unknown",
        "ref-heading-on-paragraph", "ref-page-paragraph", "ref-page-unknown",
    ];

    private static CaptionNumbering Everything() => new()
    {
        Figures = new CaptionCounter { Label = "ZQ", Suffix = ":" },
        Tables = new CaptionCounter { Label = "ZQ", Suffix = ":" },
        Lists = new CaptionCounter { Label = "ZQ", Suffix = ":" },
    };

    /// <summary>
    /// With all three counters set, a document with a counted placement writes other bytes, with the
    /// number in the file (a fixture that does not hold it proves nothing), a document that the
    /// numbering refuses is refused, and one with no counted placement writes the bytes it wrote
    /// without the numbering.
    /// </summary>
    [Theory]
    [MemberData(nameof(Cells))]
    public void ADocumentWithAllThreeCountersSet_changesExactlyTheDocumentsWithACountedPlacement(string key)
    {
        var context = key.Split('|')[0];
        var plain = CaptionR1Population.Variants(key).ToList();
        var numbered = CaptionR1Population.Variants(key, doc => doc.CaptionNumbering = Everything()).ToList();
        Assert.Equal(plain.Count, numbered.Count);

        for (var i = 0; i < plain.Count; i++)
        {
            var (variant, basePdf, baseResult) = plain[i];
            var (_, pdf, result) = numbered[i];
            var where = $"{key} {variant}";

            if (Shared.Contains(context))
            {
                Assert.True(basePdf is not null, $"{where}: the document did not save without numbering: {baseResult}");
                Assert.True(pdf is null && result.StartsWith("InvalidOperationException:", StringComparison.Ordinal), $"{where}: not refused: {result}");
            }
            else if (NullStyle.Contains(context))
            {
                Assert.True(basePdf is not null, $"{where}: the document did not save without numbering: {baseResult}");
                Assert.True(pdf is null && result.StartsWith("InvalidOperationException:", StringComparison.Ordinal), $"{where}: not refused: {result}");
            }
            else if (basePdf is null)
            {
                // Refused without numbering for its own reasons (a reference the claim or the document does not allow).
                Assert.True(pdf is null, $"{where}: refused without numbering, saved with it");
                Assert.Equal(baseResult, result);
            }
            else if (NothingCounted.Contains(context))
            {
                Assert.True(pdf is not null && pdf.AsSpan().SequenceEqual(basePdf), $"{where}: the bytes changed, though nothing is counted");
            }
            else
            {
                Assert.True(pdf is not null, $"{where}: refused with numbering: {result}");
                Assert.False(pdf.AsSpan().SequenceEqual(basePdf), $"{where}: the bytes did not change, though a placement is counted");
                AssertTheNumberIsInTheFile(pdf, key);
            }
        }
    }

    // The counters of Everything() with ChapterLevel written out as null, the value a counter that does not
    // set it has.
    private static CaptionNumbering EverythingWithNullChapterLevel() => new()
    {
        Figures = new CaptionCounter { Label = "ZQ", Suffix = ":", ChapterLevel = null },
        Tables = new CaptionCounter { Label = "ZQ", Suffix = ":", ChapterLevel = null },
        Lists = new CaptionCounter { Label = "ZQ", Suffix = ":", ChapterLevel = null },
    };

    // SHA-256 of the results of every cell of the population, saved with EverythingWithNullChapterLevel()
    // (the population's own variants with and without heading numbering). Taken from main c99ee72c in a
    // detached worktree, before the caption reference existed, with the population's reference documents.
    // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
    // #550 and #587: re-recorded for the tagged links and the Figure BBox; without the box, main's value.
    // #588: re-recorded; a tagged line now ends its last word with a space.
    // #550: re-recorded; under PDF/UA-1 a heading reference in a table cell now saves as a tagged link,
    // where main refused the document.
    // #588: re-recorded; a word at the end of a line in a table cell ends with a space.
    // #285: re-recorded; a table that a page end splits is one Table.
    private const string NumberedWithoutChapterLevelRecorded = "830C0480051AFFF9F3A4DE55DDC08E05B8808B3E418E760B43470DF6C8E1BE4A";

    /// <summary>
    /// A counter with <c>ChapterLevel = null</c> writes what a counter wrote before the property existed, for
    /// every document of the population, refusals included.
    /// </summary>
    [Fact]
    public void ACounterWithANullChapterLevel_writesWhatItWroteBefore()
    {
        var all = string.Join(
            "\n", CaptionR1Population.Keys().Select(key => key + "=" + CaptionR1Population.Outcome(key, doc => doc.CaptionNumbering = EverythingWithNullChapterLevel())));
        var actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(all)));
        Assert.True(NumberedWithoutChapterLevelRecorded == actual, $"the population hashes to {actual}, recorded {NumberedWithoutChapterLevelRecorded}");
    }

    // The label of the numbering above, in the first line of a caption: a literal string for a standard
    // font, the glyph ids of DejaVu Sans for an embedded one.
    private static void AssertTheNumberIsInTheFile(byte[] pdf, string key)
    {
        var content = string.Concat(PageContents(pdf));
        var embedded = !key.EndsWith("|None", StringComparison.Ordinal);
        var needle = embedded ? HexOf(DejaVuPath, "ZQ ").Trim('<', '>') : "(ZQ ";
        Assert.True(content.Contains(needle, StringComparison.Ordinal), $"{key}: the file holds no caption number");
    }
}
