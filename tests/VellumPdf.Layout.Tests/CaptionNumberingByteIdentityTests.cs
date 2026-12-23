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
        // #588: tagged saves re-recorded below; a tagged line now ends its last word with a space.
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["img-flow|None"] = "2D566E30E8B667F4276026F1D47F77E69AFFDBBEFDF3B8DEA1BEBE88DCDA5035",
        ["img-flow|PdfA2b"] = "7481A76DFC7824AEE4B581D0CD0A1AE7F2FD80006B0FB5326A842587524E775D",
        ["img-flow|PdfA2u"] = "8A09909241E021D0C73A8A28B52CDF9C3C2EDCA1B2E9C6C5974BF54C0A5FDAFB",
        ["img-flow|PdfA2a"] = "884FB4854B8C13EF8406A408EBAAEC9A562DD9F5AE4CB086A4BC8163F6EB7D67",
        ["img-flow|PdfUA1"] = "9DBFCD11BAD4C4CD345FA750E9EACF56E36253344A2ADBA0C53FACC013EC8034",
        ["tbl-before-flow|None"] = "A8A1BFC318A5655C0C8FFBCBE4D6CC0179FD969F4CA69A78C529D7198FBA99BD",
        ["tbl-before-flow|PdfA2b"] = "8B0EA9FFFE055B5C71A555AB3F6775B187E65E688704F7174202C923D5F2A1BE",
        ["tbl-before-flow|PdfA2u"] = "8F21BFE8190C8F4A9C8433161DD55AE2E09F268C26D8FE155418A5D97BF984DB",
        ["tbl-before-flow|PdfA2a"] = "41F398F14D40B60788FC4AF732A7708144827C05C748C12D4EC01208D3CF5083",
        ["tbl-before-flow|PdfUA1"] = "4DF3047DC91C5F0240F95F9069213D1B06D587DC6047B81AA5EC2BC74F5000CC",
        ["tbl-after-flow|None"] = "4676E8B806E28058FFDF481E8C461537BEFF5C266D49B31EB51C46FB5A0D1163",
        ["tbl-after-flow|PdfA2b"] = "60F5AF9DC09A925CBCA763A20BC8B11741CDC5A84F03266F80C22F6B187DC45A",
        ["tbl-after-flow|PdfA2u"] = "AEF7CE0D655B4E3FA2B8B894FC6E19519E4F2F6DF2F312758B66C2FDB725DC0E",
        ["tbl-after-flow|PdfA2a"] = "56103233AF6C6E393AFF8E80108E7652EDE91088F44E45C86016206A488A8C81",
        ["tbl-after-flow|PdfUA1"] = "EB4A9940F22B9BD165785D3B46A19E407A08E577D5F2D8A0CBA2956D0462B16E",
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
        ["tbl-before-split|None"] = "C331D267DEEA66D3EC52ADB84F0C665F64CF0C141BEB9C48272466AB2B4A8247",
        ["tbl-before-split|PdfA2b"] = "7AF23EFC8DFE6EEA70429C363878260DDAC1CF19235A739426C1B53D1A5BDB2A",
        ["tbl-before-split|PdfA2u"] = "4542C4992F4B9CD35AAD7FD4CA2C0E5937F47241B701CF748E4B34E71303EBE8",
        ["tbl-before-split|PdfA2a"] = "21598ADDB01197C2AAAEA1027984B9FBDF569AE22687D2BC8465ED5A868C142C",
        ["tbl-before-split|PdfUA1"] = "9F70542A60C6694B024E4ED1ADCC01B2970FDB454FC6D1B6EE833908DECDB908",
        ["tbl-after-split|None"] = "CE42B46FD7EB08730C81E7638C71FB808BC867F67DEC801EAC68DEC72337A0EF",
        ["tbl-after-split|PdfA2b"] = "1CA77AC4610FF2BC0532A837A4B3DA4CA3173F78B3757366FDE68912CACE1B22",
        ["tbl-after-split|PdfA2u"] = "575A88C5809A53CFB2DAA76765AE0043BF04E807F7CDC12D94AF1F9B6EB94DD5",
        ["tbl-after-split|PdfA2a"] = "CC6CA50BE8375701642BEFEA9626CC9BEB20E4F575F66933BDFB6A0282FAC0C5",
        ["tbl-after-split|PdfUA1"] = "417D2487C443401EA1666955CEDAEAB84DDE3D4CEC8140051AEE744505459019",
        ["list-split|None"] = "49C5817377BB3F3F46454F560943909C64C06D0BC05814CA7C81065582FAD9A4",
        ["list-split|PdfA2b"] = "3EC9CC69E0FF0255A93BD4039D8A8A8CE2E4A11D51773C10F479A1F3886C0CD9",
        ["list-split|PdfA2u"] = "157A5055C2C24696F502B17BA51C3675F8DD304B12CEC0E6B1A7B3E7B04E6A62",
        ["list-split|PdfA2a"] = "BD61F6E2F27D70CBD87F422619D07248A0D0C3C2FEAA34623C2AB2AEA556D5DA",
        ["list-split|PdfUA1"] = "4EEA6BF10B318FF28C5255B766AD5F45D9841478C4E24BA234B6C6FA0F9700E3",
        ["img-in-block|None"] = "912700C891B80767C3213DB4AD1E22EDEC90C6A4D0E330696DEA0AAD4D1C39A0",
        ["img-in-block|PdfA2b"] = "5A58B1EE810586B068F2445DFF4BBA1BA9B15D90FDAE4224608A4E28704BA282",
        ["img-in-block|PdfA2u"] = "75A337C234B7B4E8D0F7BEE977778DA0A6CAD8BAB624BE7CD4AF02C8B285802D",
        ["img-in-block|PdfA2a"] = "18925781666269F73FA2DB756A12A3788489ECF3A2A829ECCD91C64E41C0E02F",
        ["img-in-block|PdfUA1"] = "C22EA4BE73E2E950E37E9C31190AA11693075F4BB1A060697D2E16474D0D7267",
        ["img-in-artifact-block|None"] = "7B35645A48DE2A86D47C970484A61CAF72FB244E373A9355928683A4921FC39C",
        ["img-in-artifact-block|PdfA2b"] = "5A58B1EE810586B068F2445DFF4BBA1BA9B15D90FDAE4224608A4E28704BA282",
        ["img-in-artifact-block|PdfA2u"] = "75A337C234B7B4E8D0F7BEE977778DA0A6CAD8BAB624BE7CD4AF02C8B285802D",
        ["img-in-artifact-block|PdfA2a"] = "7C0BCEE9D8FDA30BBA646B71867ADF76E5ECF724C0165C609830CB4E4BEDF304",
        ["img-in-artifact-block|PdfUA1"] = "271B12D446178470C09A0723943878ADD62A07F6C488C3295786FFDD20180E90",
        ["tbl-before-renderer|None"] = "A8A1BFC318A5655C0C8FFBCBE4D6CC0179FD969F4CA69A78C529D7198FBA99BD",
        ["tbl-before-renderer|PdfA2b"] = "8B0EA9FFFE055B5C71A555AB3F6775B187E65E688704F7174202C923D5F2A1BE",
        ["tbl-before-renderer|PdfA2u"] = "8F21BFE8190C8F4A9C8433161DD55AE2E09F268C26D8FE155418A5D97BF984DB",
        ["tbl-before-renderer|PdfA2a"] = "41F398F14D40B60788FC4AF732A7708144827C05C748C12D4EC01208D3CF5083",
        ["tbl-before-renderer|PdfUA1"] = "4DF3047DC91C5F0240F95F9069213D1B06D587DC6047B81AA5EC2BC74F5000CC",
        ["tbl-after-renderer|None"] = "4676E8B806E28058FFDF481E8C461537BEFF5C266D49B31EB51C46FB5A0D1163",
        ["tbl-after-renderer|PdfA2b"] = "60F5AF9DC09A925CBCA763A20BC8B11741CDC5A84F03266F80C22F6B187DC45A",
        ["tbl-after-renderer|PdfA2u"] = "AEF7CE0D655B4E3FA2B8B894FC6E19519E4F2F6DF2F312758B66C2FDB725DC0E",
        ["tbl-after-renderer|PdfA2a"] = "56103233AF6C6E393AFF8E80108E7652EDE91088F44E45C86016206A488A8C81",
        ["tbl-after-renderer|PdfUA1"] = "EB4A9940F22B9BD165785D3B46A19E407A08E577D5F2D8A0CBA2956D0462B16E",
        ["list-renderer|None"] = "13DE4DE5A671503D1549182858C173931E7FECD67AE79ED99D22D9BCFB2CCBD0",
        ["list-renderer|PdfA2b"] = "24555993FE3072B10C282B441288C77179F843B3417912EA90EA9C29DD5C3B6F",
        ["list-renderer|PdfA2u"] = "DA7D567F78AFFB3059B03A30AAAA2B8C9E4A3E28160772421FED4F2239098778",
        ["list-renderer|PdfA2a"] = "DE7E35451D464EB835D3E32EBCEBE0BB48DC4A5B5D1116F415CBCD9748938977",
        ["list-renderer|PdfUA1"] = "AC60AFEA4254659BB7A92D12D5BED84112D4A361569F63A0D5AC3A23E176B58A",
        ["img-renderer|None"] = "2D566E30E8B667F4276026F1D47F77E69AFFDBBEFDF3B8DEA1BEBE88DCDA5035",
        ["img-renderer|PdfA2b"] = "7481A76DFC7824AEE4B581D0CD0A1AE7F2FD80006B0FB5326A842587524E775D",
        ["img-renderer|PdfA2u"] = "8A09909241E021D0C73A8A28B52CDF9C3C2EDCA1B2E9C6C5974BF54C0A5FDAFB",
        ["img-renderer|PdfA2a"] = "884FB4854B8C13EF8406A408EBAAEC9A562DD9F5AE4CB086A4BC8163F6EB7D67",
        ["img-renderer|PdfUA1"] = "9DBFCD11BAD4C4CD345FA750E9EACF56E36253344A2ADBA0C53FACC013EC8034",
        ["tbl-before-start2|None"] = "9CE509639752B92BFB2797400B86F3E273920EF39DF2E87463FB997B14BCF24B",
        ["tbl-before-start2|PdfA2b"] = "000E46FAB860E89C8A3EF299D25F1A6A47543E3E2ADC28B424E5019C139249C4",
        ["tbl-before-start2|PdfA2u"] = "D14470112D4A28489E104F224C3C2D77177F506B2A2D189E5E4B4DC594607390",
        ["tbl-before-start2|PdfA2a"] = "B077CDB7AF08F26028506EB743F057C64EA091BDD5C005FE3BD27E80E4CE8A7C",
        ["tbl-before-start2|PdfUA1"] = "778B3F013634F10ADBCDE278FF9E6CF028E37DA8EAAF93821660F47D52DF770F",
        ["tbl-after-start2|None"] = "8A11C07E50CD843BDE56E121A548BD385587E2AF22567C3942B614D939C9532A",
        ["tbl-after-start2|PdfA2b"] = "34A3B5530DD51FA734E4811CAFF8BC0F57279192E1532A90EE144C2701F15044",
        ["tbl-after-start2|PdfA2u"] = "13715EFFB390CA548642BD70489308C464D9E16B7E152E3015E8084B4CDC9C90",
        ["tbl-after-start2|PdfA2a"] = "A9A437776D4DF46D9A7D35523A333F541A6B498ED3C0135B6CA8D882E619A26B",
        ["tbl-after-start2|PdfUA1"] = "EB5C048C7662120701887A670334F6ADAE4B26C201E9BA884E42284239F78E0C",
        ["list-start2|None"] = "6E6AC7D4CECFFB2C901B059D6C142FE6CD510210172FDFAC23C4E972FF7AF83B",
        ["list-start2|PdfA2b"] = "1F7D78C96E0E597555404458E9AB1CEFC2A5FE2CE30A5C1B732FB394F40C4455",
        ["list-start2|PdfA2u"] = "1446A82CB8888FBF4EC784829A7391DB859D41CD2016048FCC9795238635EDD3",
        ["list-start2|PdfA2a"] = "D38A214C8770A2278B315CBE1DCDBE4DCB56C3C34256601AFF4C10B2B8D364D1",
        ["list-start2|PdfUA1"] = "033C3FB33938FD29FBC4E4A6667900257460830A6D462425CE6ABC528A3E749B",
        ["tbl-before-handsplit|None"] = "6B9126448962FC0115695583741954C43D0B76F67D545C5AE2793741EFF72FA8",
        ["tbl-before-handsplit|PdfA2b"] = "556D86230264539F09C3893A4025E8A58E4A7DCFEA2046646BF62B177DC30F04",
        ["tbl-before-handsplit|PdfA2u"] = "7E239F30E54497CF7E0DA46EA63A5A0F5E7BA0CB5D3E3899E7B771AC9FDA4BBA",
        ["tbl-before-handsplit|PdfA2a"] = "915F5749DA62E9E60BE54D9BAE9E9F6AF07A885F5679150CEC7AEA21D380BDA0",
        ["tbl-before-handsplit|PdfUA1"] = "411B54DA96A8EF551D7C92DDDCCE56F28D6EBA9D5A76AA63DC83A2D1A362062F",
        ["tbl-after-handsplit|None"] = "7D0B8A2267282B877D8D061C852632789A97FA90B835134FFFF5149687DEDCD0",
        ["tbl-after-handsplit|PdfA2b"] = "9C7B2D9BBAA0FD632E458B1E0ECD4527572F3ECB7186B9789F5D8BEFE35AB24D",
        ["tbl-after-handsplit|PdfA2u"] = "0C1302BFBC9E28DE5D64ECB15AB27A1671B2F7487E9F9B5D558DC16B5419D3E1",
        ["tbl-after-handsplit|PdfA2a"] = "E90C0EB68D11A009915E533C9DE0D3E686A6987CACB8C88DE64A0C3E9BF0DF73",
        ["tbl-after-handsplit|PdfUA1"] = "B3CBB1DCD4E384AE4A193F9B4D0DA9D638B6FCE7E04F181C377DA8F06D18D324",
        ["list-handsplit|None"] = "050B460BE7AADC9B98383386C868DB752BA04D20A2C6453252DAA081F666506D",
        ["list-handsplit|PdfA2b"] = "E2D4F87A7A320CED6D26EE6F470D2D1858709E495314401EC0E81FDB4C5B012C",
        ["list-handsplit|PdfA2u"] = "C390C4969E09425C25F46634D1068D18A4A17290438F21853AB305B55091AE37",
        ["list-handsplit|PdfA2a"] = "F3CD2C3E66FB550EC59BD06AE15A937E8E330BDA3CBAE5FD0D26F21C78CFAB3E",
        ["list-handsplit|PdfUA1"] = "B695C523C5A7993F8FDB6D858B8E1170DB4650F2AAC2FD82007019F4FD95B789",
        ["img-null-style|None"] = "2D566E30E8B667F4276026F1D47F77E69AFFDBBEFDF3B8DEA1BEBE88DCDA5035",
        ["img-null-style|PdfA2b"] = "7481A76DFC7824AEE4B581D0CD0A1AE7F2FD80006B0FB5326A842587524E775D",
        ["img-null-style|PdfA2u"] = "8A09909241E021D0C73A8A28B52CDF9C3C2EDCA1B2E9C6C5974BF54C0A5FDAFB",
        ["img-null-style|PdfA2a"] = "884FB4854B8C13EF8406A408EBAAEC9A562DD9F5AE4CB086A4BC8163F6EB7D67",
        ["img-null-style|PdfUA1"] = "9DBFCD11BAD4C4CD345FA750E9EACF56E36253344A2ADBA0C53FACC013EC8034",
        ["tbl-null-style|None"] = "A8A1BFC318A5655C0C8FFBCBE4D6CC0179FD969F4CA69A78C529D7198FBA99BD",
        ["tbl-null-style|PdfA2b"] = "8B0EA9FFFE055B5C71A555AB3F6775B187E65E688704F7174202C923D5F2A1BE",
        ["tbl-null-style|PdfA2u"] = "8F21BFE8190C8F4A9C8433161DD55AE2E09F268C26D8FE155418A5D97BF984DB",
        ["tbl-null-style|PdfA2a"] = "41F398F14D40B60788FC4AF732A7708144827C05C748C12D4EC01208D3CF5083",
        ["tbl-null-style|PdfUA1"] = "4DF3047DC91C5F0240F95F9069213D1B06D587DC6047B81AA5EC2BC74F5000CC",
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
        ["tbl-twice|None"] = "1FF602C5A41EFE9564659666C9D09560E3B04D0C15DAD0EA750F2096A895CA3E",
        ["tbl-twice|PdfA2b"] = "370716C5DDF248CE4DEEB7B3575518A54541D4C697D7F6009129386DF3DC9676",
        ["tbl-twice|PdfA2u"] = "CF26A6705F4F3D5E17310C65EA35D965CC1463F05C520A93C439F532949021ED",
        // #550 and #587: a tagged link and a Figure BBox. To be recorded.
        // #550 and #587: a tagged link and a Figure BBox. To be recorded.
        ["tbl-twice|PdfA2a"] = "93F443112D3E8ECF89CB1DC60A4C0F02E893BAC814A8AA9880ADC6BEB271FD0E",
        ["tbl-twice|PdfUA1"] = "00051D4F5C9A34702AB7416C1398FC7EA577E21F9E9D0361D8EF6B5F4A96292F",
        ["img-twice|None"] = "0A751C0E293AF05E68C72260005AE73F03CD4A55999627EFEB5D76590A75E0AB",
        ["img-twice|PdfA2b"] = "AE1CD1988738F7C19FA3FF000E6E4C2E98922D915FDF8E38F6BE0D2083B740FA",
        ["img-twice|PdfA2u"] = "AB51C4AF0FEFC6042E15A7AF13923B803B5DEC9F9947B9C62815A32A1E066F01",
        ["img-twice|PdfA2a"] = "09D76A57DF0C6AA35F28CEA8EEA0E271D70E57F7441E8D2EB15EF454819EF40F",
        ["img-twice|PdfUA1"] = "E8565FF43E908F4B39D8D2477E8CEE8DB70328698E752B93192C57F8EC5B8F80",
        ["one-caption-image-and-table|None"] = "A435FEAFBCF2BB39F9B4FFF18D42063C30403EFE5183E9EE957EBA82161A2D80",
        ["one-caption-image-and-table|PdfA2b"] = "B0E0D5E002F3D1F5ABBB49F0BF9804B0E8FC0EE3BB21433CA88229FBD1A47AAF",
        ["one-caption-image-and-table|PdfA2u"] = "19592B621E4319EF5FE607E8928A619E9F39B8329F0ACE1486AAB39FAA2880EB",
        ["one-caption-image-and-table|PdfA2a"] = "993A2BFEED2C1A9807CB857C699D124081FD378AD591B34917BA93037880E48F",
        ["one-caption-image-and-table|PdfUA1"] = "C71B2A6B00A1922F03BA01C15958B6427175EF202E125FF0BF8D48C4A8EA7BEE",
        ["one-caption-two-tables|None"] = "1FF602C5A41EFE9564659666C9D09560E3B04D0C15DAD0EA750F2096A895CA3E",
        ["one-caption-two-tables|PdfA2b"] = "370716C5DDF248CE4DEEB7B3575518A54541D4C697D7F6009129386DF3DC9676",
        ["one-caption-two-tables|PdfA2u"] = "CF26A6705F4F3D5E17310C65EA35D965CC1463F05C520A93C439F532949021ED",
        ["one-caption-two-tables|PdfA2a"] = "93F443112D3E8ECF89CB1DC60A4C0F02E893BAC814A8AA9880ADC6BEB271FD0E",
        ["one-caption-two-tables|PdfUA1"] = "00051D4F5C9A34702AB7416C1398FC7EA577E21F9E9D0361D8EF6B5F4A96292F",
        ["img-flow-and-artifact-block|None"] = "AC999B76E61EA2B3881D268A76BC5F27807103CA90D7CBD4D82776730BAE4B44",
        ["img-flow-and-artifact-block|PdfA2b"] = "9E467FFE669202EB73793CFBBAF2EA8BD504E97BA50B99B1B0926DE61CA630DF",
        ["img-flow-and-artifact-block|PdfA2u"] = "7B7DD2DBE2445ED2924A907CD091D17422F842DE5468D2826D12F0AE355EC3B6",
        ["img-flow-and-artifact-block|PdfA2a"] = "722E49608F366104E01E95601FB3EDBE7595402A20EAAF0E7A9A1BB36BB9C858",
        ["img-flow-and-artifact-block|PdfUA1"] = "28BD263D79E1B2D1D2573B19C5D64C4481AB7A58B66E7D9473876FDC70D36B3D",
        ["caption-run-anchor|None"] = "99BC56B419E9E02E54960655B1CBC2144BAE59AA69ACB9418D581D8A1CA8EE48",
        ["caption-run-anchor|PdfA2b"] = "09B48660E9F06CE35E18CD8535EF554D505CF4A17E5473B079BAADFB1090BFE8",
        ["caption-run-anchor|PdfA2u"] = "66D4923D1A5DDD4471FAD5AE9C45DAE252998D9975E5E0BFAAE0991BDFF85B13",
        ["caption-run-anchor|PdfA2a"] = "293E1EA7589644AD832C5CE15B538BC72909C1008AC6F92BE3A9FBFEF3102136",
        ["caption-run-anchor|PdfUA1"] = "F8A07268B513F8B5B285EEFE89EC3FAF34CC625B926430BABA76BC5C25771E7E",
        ["caption-page-reference|None"] = "875975BAC411FD2339CA09AE1CC68BE04E27B73EE92C0C198ABA062A60259770",
        ["caption-page-reference|PdfA2b"] = "901068F1E5852D36FC4E139E3E15B8A0554C8DF05627CF92A041A44FEA2127FF",
        ["caption-page-reference|PdfA2u"] = "048DEF03830C3F068F29C152F8BCE38A770493B165C149796E5D7B19C28413EB",
        ["caption-page-reference|PdfA2a"] = "A5D7D397720CF0A3386E2DF02CD3C472A34F350A417DB534CA4E91787A8ED102",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["caption-page-reference|PdfUA1"] = "RECORD-LINK-AND-BBOX",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["caption-heading-reference|None"] = "886B5D0D6A4A7B2E4975F2C608E0987048137568E682457EF952D91E1FFC7487",
        ["caption-heading-reference|PdfA2b"] = "03FEB9BFBBCEC8BE655B4649C354F27B1AAC8105EC8470B5E47F9A8047BCDED5",
        ["caption-heading-reference|PdfA2u"] = "6B88EB4AE6D5F64D691A7C945609C03A1023CCBF5E105F55B7B724518A3C938A",
        ["caption-heading-reference|PdfA2a"] = "C814F93E4BBD18E2B062A5843FE73B4188F8077C6A16F7C618EB164E416466B9",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["caption-heading-reference|PdfUA1"] = "RECORD-LINK-AND-BBOX",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["tbl-before-wrapper|None"] = "A8A1BFC318A5655C0C8FFBCBE4D6CC0179FD969F4CA69A78C529D7198FBA99BD",
        ["tbl-before-wrapper|PdfA2b"] = "8B0EA9FFFE055B5C71A555AB3F6775B187E65E688704F7174202C923D5F2A1BE",
        ["tbl-before-wrapper|PdfA2u"] = "8F21BFE8190C8F4A9C8433161DD55AE2E09F268C26D8FE155418A5D97BF984DB",
        ["tbl-before-wrapper|PdfA2a"] = "41F398F14D40B60788FC4AF732A7708144827C05C748C12D4EC01208D3CF5083",
        ["tbl-before-wrapper|PdfUA1"] = "4DF3047DC91C5F0240F95F9069213D1B06D587DC6047B81AA5EC2BC74F5000CC",
        ["tbl-in-flow-and-wrapper|None"] = "1FF602C5A41EFE9564659666C9D09560E3B04D0C15DAD0EA750F2096A895CA3E",
        ["tbl-in-flow-and-wrapper|PdfA2b"] = "370716C5DDF248CE4DEEB7B3575518A54541D4C697D7F6009129386DF3DC9676",
        ["tbl-in-flow-and-wrapper|PdfA2u"] = "CF26A6705F4F3D5E17310C65EA35D965CC1463F05C520A93C439F532949021ED",
        ["tbl-in-flow-and-wrapper|PdfA2a"] = "93F443112D3E8ECF89CB1DC60A4C0F02E893BAC814A8AA9880ADC6BEB271FD0E",
        ["tbl-in-flow-and-wrapper|PdfUA1"] = "00051D4F5C9A34702AB7416C1398FC7EA577E21F9E9D0361D8EF6B5F4A96292F",
        ["ref-heading-paragraph|None"] = "D00331D824EE3B73EC92116C20463986BA76837D003A3405661A92B8F474FB39",
        ["ref-heading-paragraph|PdfA2b"] = "B5916BD3CAAA55CF634CC812FD11365B99D9E41CCE9D251EE3E1D2899BBCAAB3",
        ["ref-heading-paragraph|PdfA2u"] = "2AE3336539B5CB5873752FB1A91E80F2EE7BC6AA87BDAB3C339981DED8F0DB1A",
        ["ref-heading-paragraph|PdfA2a"] = "976342FEF6A41F9FBD451FE09F6330C1A50CCFE6D2E33FF4F8A8C1B13147EB81",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-paragraph|PdfUA1"] = "6347198617AD861AE9BFD90EB22DE9E5BC3300FB01A63D9C491EBA11DF806649",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-heading-title|None"] = "416FC6414F7BBB7792315D583B63C3D1425D719EEA7A31A7E546DEFB6862CD6C",
        ["ref-heading-title|PdfA2b"] = "04748DFABEA6A5E7F432F2C8123A2B9468E91900565DD70C59FEFA22AB88ADA4",
        ["ref-heading-title|PdfA2u"] = "36226BAC3A61C6B5041BBCB9CAA4CD5D61F34F1AF58685B963064D7D878F87B8",
        ["ref-heading-title|PdfA2a"] = "09E829D38F8F89C7B525D7DD987CF27B3A6E795BB9B333F19A2D010742A1BBD2",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-title|PdfUA1"] = "16D4DB4980C5FFE429914BF4DF037607D3F5A6676CACE8C1EEC3C5F95B9FDA66",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-heading-table-cell|None"] = "5F20CF59D64BF2458E9C47597334D34A6A37B69908FDE9BA186233508E46E9D0",
        ["ref-heading-table-cell|PdfA2b"] = "8604EADC68161D0C5A035DECFBCBDA979B47EF9B365D3FFA940F3E9FE201C55A",
        ["ref-heading-table-cell|PdfA2u"] = "A2584D94C6DB7D04E8228092EE287BCAD10DBCCBF242BD29B44D0DD54FC35944",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-table-cell|PdfA2a"] = "6A68BA098A052209E37AE3B7D29B18224A2B1E431C266898288C0CB65FC39F8A",
        ["ref-heading-table-cell|PdfUA1"] = "7DD0AE81F41E4DA7686C6B494BA7FFE0B92A17AD25F1748C359B07003ADD3E56",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-heading-list-item|None"] = "3809A69CE992BC5C0D9E42349E60D45BD918422452B3C253113AF046ED2F18AD",
        ["ref-heading-list-item|PdfA2b"] = "C64234A9C4406341FDF73B4CB69318250B95EF2FD402EC50C9F9D9D679D90129",
        ["ref-heading-list-item|PdfA2u"] = "07A62A6FFFDBE3BE4108192570B61BBC46A12A674E20A31A3ABCA18B24BFE602",
        ["ref-heading-list-item|PdfA2a"] = "D86D278A0C8522375C4682CBDCA472D2BD61982EE219CC662EFF07C1D2A97F3F",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-list-item|PdfUA1"] = "8E659607C1252BF84B6B158D037ED41CF5B6AD352D40F290CE6264B520F77450",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-heading-in-block|None"] = "8802DE4A261BE68BD98CADC03F6F28A2361CE448E51EF7C794C8C9BFAE66B92F",
        ["ref-heading-in-block|PdfA2b"] = "3007C17BEE0D27625329EE7F579BECCB5590CE27004F140D438BE904EA9B67DF",
        ["ref-heading-in-block|PdfA2u"] = "A7A6B54619A67F8C0F20ADDA02524A6EE653821F9DEAC81D170D6EE14E25EDBE",
        ["ref-heading-in-block|PdfA2a"] = "D99C8BF763FB05FC64AC57216C081786D34AEE092C030507E9F21590A2DE03D1",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-in-block|PdfUA1"] = "DF0B68B3FAEB175A916A3A23A0BF5FAFD467FAD7131B7EC6B66E5EBD02C7D162",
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
        ["ref-page-paragraph|PdfUA1"] = "FF0603B563BF42086780A7A343C66D339A8C18EA5273DBBAACEFEC14293AC6FD",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-page-captioned-table|None"] = "64145C68D1E74C348C7F1985A2BD29BF8B137F4A31F61377E550E60AA91A3546",
        ["ref-page-captioned-table|PdfA2b"] = "620CB57FCFC17364DA02A64A55427E65C55C72DB562FCC4C6CCB581919263037",
        ["ref-page-captioned-table|PdfA2u"] = "E9E4DDC44E310457F3253033EF351269AD0AD29B178B68793A434F30F35C6179",
        ["ref-page-captioned-table|PdfA2a"] = "7632335B9FD4274C799B0020D39E4D9484072FF7960DFBAA0E0B64D0DAA4F25A",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-page-captioned-table|PdfUA1"] = "27806A5A434C130E8BD8801ED94CD845F26BA46265277E03EC4784A50359E75A",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        // #550 and #587: a tagged link and a Figure BBox. To be recorded.
        ["ref-page-captioned-image|None"] = "0A3277C29C6AE6506F3E77E3A8299E843CACB2DD8638EFBF1905058E3D21B0D5",
        ["ref-page-captioned-image|PdfA2b"] = "6A43B648099F4733E588AA1507EC47F1CE913DBE86461FC223F46D6C0FD00325",
        ["ref-page-captioned-image|PdfA2u"] = "2E94B85E710375833B0DDF4EDAF337665FFEE48B690DE02E538D22B8D27D8BD6",
        ["ref-page-captioned-image|PdfA2a"] = "3741837FCC8892462BB4A7CD00C3CDA2FFF082DF8A69111A7A9CB9F3DABD67FF",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-page-captioned-image|PdfUA1"] = "RECORD-LINK-AND-BBOX",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-page-captioned-list|None"] = "26E4A6EDCE0071431A2A2956018DC5EB71574AF783D330EA7728B2249023BFB9",
        ["ref-page-captioned-list|PdfA2b"] = "B111D34F3661173CCA6FF3CCABB77FDF3AB7A2C917E02964C60F277E9BEA72D5",
        ["ref-page-captioned-list|PdfA2u"] = "DDABC0E9EE7D46ACBCC673F061C0A0CA90AE75C5F3A2FEADA8A5FF1473D9720A",
        ["ref-page-captioned-list|PdfA2a"] = "5993FD043A326B5ED8CC9EBD2B3DB85CE07E6BAF6BF43D58E135D22A33216556",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-page-captioned-list|PdfUA1"] = "BCFCC6523F6F1F37DE8845983E2929DFBBCBC3DD7F88EE87859554F860015421",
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
    // #550 and #587: the PDF/UA-1 cells hold tagged links and figures have a BBox. To be recorded.
    // #550: re-recorded; the references of the PDF/UA-1 cells now save as tagged links.
    // #588: re-recorded; a tagged line now ends its last word with a space.
    private const string NumberedWithoutChapterLevelRecorded = "RECORD-LINK-AND-BBOX";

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
