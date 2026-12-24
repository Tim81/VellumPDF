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
        ["img-flow|None"] = "074B46FB3B64A616ED09BA617449E833E4D30D707902897AE9F5968AB866D0ED",
        ["img-flow|PdfA2b"] = "89F0CFFCA55BED7F0869609315180D26A2A364FC844A43DC475118FB3860B5E7",
        ["img-flow|PdfA2u"] = "193B9F0ACC0CB5B5F7E11B8DA80D2EEF823EAC054258D3FE0A011249DDD517C9",
        ["img-flow|PdfA2a"] = "4A1887D13855FC889A92725E5EA06FC74C02DB1FE2B977CDE54EAA63B227F413",
        ["img-flow|PdfUA1"] = "8B85B3633F7ABFDEE7FA2010D94A0749FDAE7A75AB4863D03F061FCBF5AD8850",
        ["tbl-before-flow|None"] = "A763348E91B9770D03BC242FCAC954C63D2AA26C9EEF5B92112153C2FF300A78",
        ["tbl-before-flow|PdfA2b"] = "FB58FC963FD0D223A9B4EB7A3FEC60E2C32D195A9B60856DFEF3AD4B3A8DEBA2",
        ["tbl-before-flow|PdfA2u"] = "07B152E72E8459710A3AE5B1721ACB984BF474E27ADDC9BE424C56CD4F5B0DEE",
        ["tbl-before-flow|PdfA2a"] = "CB2657BEC53D3E38DF3B6DE08D40D905338FF98E2DD77132B22974D152F400F6",
        ["tbl-before-flow|PdfUA1"] = "4DD432E7BB3B768A51C615A53F794528721A196614B5203FAEB8E7C830273A98",
        ["tbl-after-flow|None"] = "EADCC1F631061C898F4CBD6500D9E24F18B6DF2DC2F0DDDDA29BD270DE7B1791",
        ["tbl-after-flow|PdfA2b"] = "CD13C72C31D1DAAD124F2542DAFF4A61D8F916F93610AA61C15CAABD95C12CCB",
        ["tbl-after-flow|PdfA2u"] = "83557828EAF3F89701A6422642EF0E245AB8AFAFAFB6D1A6946688D8C524C006",
        ["tbl-after-flow|PdfA2a"] = "5EFBAB0144362C788E6684FE050BB1DAD00A9C6AAA289043E20A7E67D15C8C9C",
        ["tbl-after-flow|PdfUA1"] = "20CBDB7D9F7F81BA1E5F6DC7063FCA11EF1F00FF99F4A360C09044C3254FAEF9",
        ["list-before-flow|None"] = "1BB2754F796183C81698AD427017D353381394F9D0474105012E9433696D332A",
        ["list-before-flow|PdfA2b"] = "76916AF9290263FF51F2613A2E3910D918B95B76A99E3AE96BAB687FFD1810B3",
        ["list-before-flow|PdfA2u"] = "831CBD9D4C6A1FA63F7A723DB2DD020A3A0F27A3B99CDCAA4D69A460C9CBF16F",
        ["list-before-flow|PdfA2a"] = "66E7D29ECFA224ABD3DA9BECDF3BA5AF3784C034E93607843FE35B1CBACB88E1",
        ["list-before-flow|PdfUA1"] = "EA5A4121DCF0C2FDB257635B774F626EFECF8E085083A776C12D3E7BB75974B1",
        ["list-no-items|None"] = "42956DA448C46CD0C0B3FBF39A82F9BC5E8B888C219A4D516FB6B80086FB8DD6",
        ["list-no-items|PdfA2b"] = "A8185B0DA5745F7D3E70D5DEC7191D7675BBD688D7CD65208CF1C8226DAEE746",
        ["list-no-items|PdfA2u"] = "35AB6684C85DB47FCA52F745D93A7D44B2A04789108216EEC3C09731887BE0FF",
        ["list-no-items|PdfA2a"] = "F0205F2C4ABBCB40FA83810E8F86F29D277A59C2E7E99A7DCC6F5C62BFD0237F",
        ["list-no-items|PdfUA1"] = "505733341BBC70DA57AB99AD08ED7357790A0B45E58BEE0A43BD630191172CB3",
        ["tbl-before-split|None"] = "5840A172E3C04A77B39EE384CEE5EC9ED2AB04E915F9398C1FC736CC0562394A",
        ["tbl-before-split|PdfA2b"] = "56A5EFF9EB61315C9697BE26D45CB60D049A39B63E5F39A8E8CF417FE07A706D",
        ["tbl-before-split|PdfA2u"] = "C1589F5C6498BFE3FD81AB63673E4A8646BB0064FAAA67BA32FE462A7194CA68",
        ["tbl-before-split|PdfA2a"] = "905DB8124FA8EA9C4969A83D0902E59E8B59AF7689879A28E64D66B5CDE4F0FE",
        ["tbl-before-split|PdfUA1"] = "3211B26FCD6EC8CD81E49BE42EEB5B76294BDE137F3609C2371939AD92EE707D",
        ["tbl-after-split|None"] = "70EAB74D0F9CE55A5AFC133D5AEB2D444DA33E8A654243079007A29B3A37F5C3",
        ["tbl-after-split|PdfA2b"] = "2492E45DC54656FF36F24D25DA7ABE336684312B4F0F6BD382AC8E3F13B1F370",
        ["tbl-after-split|PdfA2u"] = "A3C347FFB53CFCEAD567CD910EE7BAF5A47D2D40D520A6B7E9E088A50B3762AD",
        ["tbl-after-split|PdfA2a"] = "F4F280075C6416E5FF7CFA531230A8086ADF7AE2DACFCC702A63EE6CA34A14F5",
        ["tbl-after-split|PdfUA1"] = "1ED7181B9B6DE3D26AC2FC39A2FABFC6C78502BE5EF38C8FE282D69FE41F5E32",
        ["list-split|None"] = "2E56F74FD7734BB42C7400A2C4B59F7716B1F11183DAAF4D019312A793B7A093",
        ["list-split|PdfA2b"] = "152EA21A7C8628C5C84FCE06A1C0ED90C753C918D74FF8F8DD731EB51F524CDA",
        ["list-split|PdfA2u"] = "F9A1557303C6E5CC08EE659CA4BED4CE6D3269BBE33D082038A8FDE11F67506D",
        ["list-split|PdfA2a"] = "09EC49F85018437979EAEF62E87D824E0B26C2DA1247DF6B31C0CD942F0BDD60",
        ["list-split|PdfUA1"] = "FC239105F086C6D9D2CEE2A3A4C178C8B254B0C3B14286BC7A1512359473EECB",
        ["img-in-block|None"] = "940652F220C91E87A9277B99BE510EBE13A4E67445DEACA4978540716EFEE95D",
        ["img-in-block|PdfA2b"] = "A68B55EBB1135C15752222B261D4340B543BB628E048A0BFE695B3FC58FB6393",
        ["img-in-block|PdfA2u"] = "05EA42138E801EE603C0D252170E973D600CB67017434CB9C50A9A751427331C",
        ["img-in-block|PdfA2a"] = "4CBA03283C0A3D8F8284FCE60EA41E9F5A1E434E1D941D1718D43A9FA46CAE60",
        ["img-in-block|PdfUA1"] = "D710F317470215E17C58D8E78C4704BE90CF25575B9F90A7D781FE50E994D9CA",
        ["img-in-artifact-block|None"] = "73B87D6E41B3960EBD8774F9BE78160EB42F541E05D648690C45A02F2EBAE921",
        ["img-in-artifact-block|PdfA2b"] = "A68B55EBB1135C15752222B261D4340B543BB628E048A0BFE695B3FC58FB6393",
        ["img-in-artifact-block|PdfA2u"] = "05EA42138E801EE603C0D252170E973D600CB67017434CB9C50A9A751427331C",
        ["img-in-artifact-block|PdfA2a"] = "4EA6F963E6F495DF8BA6BED2744F19B52DD120452FD75B85AB7EB0ECA14E42AC",
        ["img-in-artifact-block|PdfUA1"] = "44D9E9F52BE9A7C91C41A13AB4300462164915B7B1B563410A34244D406CB0B1",
        ["tbl-before-renderer|None"] = "A763348E91B9770D03BC242FCAC954C63D2AA26C9EEF5B92112153C2FF300A78",
        ["tbl-before-renderer|PdfA2b"] = "FB58FC963FD0D223A9B4EB7A3FEC60E2C32D195A9B60856DFEF3AD4B3A8DEBA2",
        ["tbl-before-renderer|PdfA2u"] = "07B152E72E8459710A3AE5B1721ACB984BF474E27ADDC9BE424C56CD4F5B0DEE",
        ["tbl-before-renderer|PdfA2a"] = "CB2657BEC53D3E38DF3B6DE08D40D905338FF98E2DD77132B22974D152F400F6",
        ["tbl-before-renderer|PdfUA1"] = "4DD432E7BB3B768A51C615A53F794528721A196614B5203FAEB8E7C830273A98",
        ["tbl-after-renderer|None"] = "EADCC1F631061C898F4CBD6500D9E24F18B6DF2DC2F0DDDDA29BD270DE7B1791",
        ["tbl-after-renderer|PdfA2b"] = "CD13C72C31D1DAAD124F2542DAFF4A61D8F916F93610AA61C15CAABD95C12CCB",
        ["tbl-after-renderer|PdfA2u"] = "83557828EAF3F89701A6422642EF0E245AB8AFAFAFB6D1A6946688D8C524C006",
        ["tbl-after-renderer|PdfA2a"] = "5EFBAB0144362C788E6684FE050BB1DAD00A9C6AAA289043E20A7E67D15C8C9C",
        ["tbl-after-renderer|PdfUA1"] = "20CBDB7D9F7F81BA1E5F6DC7063FCA11EF1F00FF99F4A360C09044C3254FAEF9",
        ["list-renderer|None"] = "1BB2754F796183C81698AD427017D353381394F9D0474105012E9433696D332A",
        ["list-renderer|PdfA2b"] = "76916AF9290263FF51F2613A2E3910D918B95B76A99E3AE96BAB687FFD1810B3",
        ["list-renderer|PdfA2u"] = "831CBD9D4C6A1FA63F7A723DB2DD020A3A0F27A3B99CDCAA4D69A460C9CBF16F",
        ["list-renderer|PdfA2a"] = "66E7D29ECFA224ABD3DA9BECDF3BA5AF3784C034E93607843FE35B1CBACB88E1",
        ["list-renderer|PdfUA1"] = "EA5A4121DCF0C2FDB257635B774F626EFECF8E085083A776C12D3E7BB75974B1",
        ["img-renderer|None"] = "074B46FB3B64A616ED09BA617449E833E4D30D707902897AE9F5968AB866D0ED",
        ["img-renderer|PdfA2b"] = "89F0CFFCA55BED7F0869609315180D26A2A364FC844A43DC475118FB3860B5E7",
        ["img-renderer|PdfA2u"] = "193B9F0ACC0CB5B5F7E11B8DA80D2EEF823EAC054258D3FE0A011249DDD517C9",
        ["img-renderer|PdfA2a"] = "4A1887D13855FC889A92725E5EA06FC74C02DB1FE2B977CDE54EAA63B227F413",
        ["img-renderer|PdfUA1"] = "8B85B3633F7ABFDEE7FA2010D94A0749FDAE7A75AB4863D03F061FCBF5AD8850",
        ["tbl-before-start2|None"] = "3E407447CAE546A5FDDC76E6D6CED627526E455AD38254BDF0DF1607B5503502",
        ["tbl-before-start2|PdfA2b"] = "0450B474785E34E7A766F3A8F0621DB17CC22AF6B1BD04D982F1432738850F35",
        ["tbl-before-start2|PdfA2u"] = "DCFB95BC20E8EBDCECBC1B07171B61E98DC26C5E9FD5FA4341C13FABE282F579",
        ["tbl-before-start2|PdfA2a"] = "B0B3D1360AF563C80AE54E30AD6CAF9795E6868B0B234B091AF38ECA5AA43AE4",
        ["tbl-before-start2|PdfUA1"] = "AECF5212DC6D56EE50A8F5377905BD7D709AB441F774C4CCD036E72D96280B0B",
        ["tbl-after-start2|None"] = "55DC64F0FE75B348D180A591D4F7D1A959AA12957E6AF1EE39C6278508FD1CD6",
        ["tbl-after-start2|PdfA2b"] = "EBAE99AD11F17C4D375D6951EBA241722BEC81B0E61A2ED054FD778CEB8E20E8",
        ["tbl-after-start2|PdfA2u"] = "1F50A192A32E0CFF96EFC0D6F329AEA9D496834155832C7A534A941491E5D6CC",
        ["tbl-after-start2|PdfA2a"] = "23AD68CE060CF0997AD362DA81C4C1DA59B310392EFC686AD0F2B00E298F2A40",
        ["tbl-after-start2|PdfUA1"] = "2624BE274C5D19084D15215F3819DEECAE3DF2C11C2C50A264FC5551DA5A507C",
        ["list-start2|None"] = "5C8363651CF7083DD1700DD0B887B4122615D569199A3829EB1CBC68335CEB65",
        ["list-start2|PdfA2b"] = "B59E03B13B4BDBED87A8294A6013B168E788767D700C072E7D7DE71F2F5D937C",
        ["list-start2|PdfA2u"] = "00E747E20D3DC5AFEA8BEF48A691A49BF9D8158174DECD5321E779E27BAD49BA",
        ["list-start2|PdfA2a"] = "89F7D8F56E62948159C9A706E5D0D90D8064A2D0ECB207345A8535AA69EC63F2",
        ["list-start2|PdfUA1"] = "8B323E5292FEAE184B93138EFDEF3C39474DDCC23458A89BAE5487E73B2B9781",
        ["tbl-before-handsplit|None"] = "30645CF379F5C95F382AEB6532EF80E5BB18E70E1F7C2B251CE936F599BF86DD",
        ["tbl-before-handsplit|PdfA2b"] = "D64FE6A193BCEDABFA2512FAB39C104A06EA2191343ADCA7443B2D8026CC37D9",
        ["tbl-before-handsplit|PdfA2u"] = "E7BBEFDA3726F37C17B9C2C23E0983B2F61A3133FD074A200395776312059EA0",
        ["tbl-before-handsplit|PdfA2a"] = "AA64785AC828087BCEBFE2CBC5189EAA384F87F0F8969DD6813CF607B9AB1484",
        ["tbl-before-handsplit|PdfUA1"] = "66DA0B862684293CAFB958D64E30C352025E464F026FCD033AFE7D5EEAB66591",
        ["tbl-after-handsplit|None"] = "C63F0F05556DA2FA8311CCE585E0F74FBD01132235D552FEB6B1F661076DB726",
        ["tbl-after-handsplit|PdfA2b"] = "504AD5D22EFC45FABD2419A09C96A1EEC9785332E3C549CA83EAF6E2FFFA99F9",
        ["tbl-after-handsplit|PdfA2u"] = "503DA8306B343098D9F80C053FDA4E7B4634360D78D9E2433FE7A5C190B4E107",
        ["tbl-after-handsplit|PdfA2a"] = "78519D3DB6F9D2C7C56E5EC3C8AC9A3506EE2B1E57E10404E3432CDCE6DC1E58",
        ["tbl-after-handsplit|PdfUA1"] = "EB6605A3A072BCFBCF353F02513AEA59BA3A8F47FDD57865CB6BC2E117218E38",
        ["list-handsplit|None"] = "47270ED4FFA7AD1819B9EB0C3FC7CA4C7FF4A7D077D8F7AFFEA779C7D5F52E65",
        ["list-handsplit|PdfA2b"] = "3DDE3DA088CB8AC6E40DDBA270BB95B2170B5FEE84652A77EF4D1BCE80E715B4",
        ["list-handsplit|PdfA2u"] = "33651C172BB99C661A62D32A70E0E4C841B33F1794AAFDC024D44A3D08760F2E",
        ["list-handsplit|PdfA2a"] = "AD13838C5E53563A1F0DA6683B85A47E4A15B30301C295447F1A1D9E2708FBA7",
        ["list-handsplit|PdfUA1"] = "8D7176C681A95B0EFB1C25E6B9D6348FE29AFD74AAD1C4D03C6847750741E4C5",
        ["img-null-style|None"] = "074B46FB3B64A616ED09BA617449E833E4D30D707902897AE9F5968AB866D0ED",
        ["img-null-style|PdfA2b"] = "89F0CFFCA55BED7F0869609315180D26A2A364FC844A43DC475118FB3860B5E7",
        ["img-null-style|PdfA2u"] = "193B9F0ACC0CB5B5F7E11B8DA80D2EEF823EAC054258D3FE0A011249DDD517C9",
        ["img-null-style|PdfA2a"] = "4A1887D13855FC889A92725E5EA06FC74C02DB1FE2B977CDE54EAA63B227F413",
        ["img-null-style|PdfUA1"] = "8B85B3633F7ABFDEE7FA2010D94A0749FDAE7A75AB4863D03F061FCBF5AD8850",
        ["tbl-null-style|None"] = "A763348E91B9770D03BC242FCAC954C63D2AA26C9EEF5B92112153C2FF300A78",
        ["tbl-null-style|PdfA2b"] = "FB58FC963FD0D223A9B4EB7A3FEC60E2C32D195A9B60856DFEF3AD4B3A8DEBA2",
        ["tbl-null-style|PdfA2u"] = "07B152E72E8459710A3AE5B1721ACB984BF474E27ADDC9BE424C56CD4F5B0DEE",
        ["tbl-null-style|PdfA2a"] = "CB2657BEC53D3E38DF3B6DE08D40D905338FF98E2DD77132B22974D152F400F6",
        ["tbl-null-style|PdfUA1"] = "4DD432E7BB3B768A51C615A53F794528721A196614B5203FAEB8E7C830273A98",
        ["list-null-style|None"] = "1BB2754F796183C81698AD427017D353381394F9D0474105012E9433696D332A",
        ["list-null-style|PdfA2b"] = "76916AF9290263FF51F2613A2E3910D918B95B76A99E3AE96BAB687FFD1810B3",
        ["list-null-style|PdfA2u"] = "831CBD9D4C6A1FA63F7A723DB2DD020A3A0F27A3B99CDCAA4D69A460C9CBF16F",
        ["list-null-style|PdfA2a"] = "66E7D29ECFA224ABD3DA9BECDF3BA5AF3784C034E93607843FE35B1CBACB88E1",
        ["list-null-style|PdfUA1"] = "EA5A4121DCF0C2FDB257635B774F626EFECF8E085083A776C12D3E7BB75974B1",
        ["artifact-block-twice|None"] = "C1EE9BA9D73B1967B889DAB4E968F0BE8BFBE5397BC957883BD32FAAF15FAD93",
        ["artifact-block-twice|PdfA2b"] = "C5A992122CC1F72C384D433FE9FC50027EF14FB4E25A87F98499DE995F5EEE12",
        ["artifact-block-twice|PdfA2u"] = "F55784DDE879EB93DB1B313CB8ECD74FE33602B41B996B4EA5C9615E2DFA9009",
        ["artifact-block-twice|PdfA2a"] = "36D0EE1E8AA1340E9A00EB1F8B42B219A2BF8EDF57BB3D8A9AE30061548C6EC2",
        ["artifact-block-twice|PdfUA1"] = "6D0897A620B07E9B7331540160FD47E2A6DA0CD6AC37D0E52A07B7DBA4321F82",
        ["tbl-twice|None"] = "47193F46968BDB8897B2B78C4F193CE620AB3C09FC33B787423B0053ACD61D70",
        ["tbl-twice|PdfA2b"] = "27082DAF9A6742407C38856EB97E4DEAF27932BDE0BD7D2F67AF48C46208073E",
        ["tbl-twice|PdfA2u"] = "F8ACBCD657D41ECD92752BB0CF465B692A8880CCBBE3A408C0FDA986C59D6908",
        ["tbl-twice|PdfA2a"] = "0FCED80C6CC38C804021436DFBF26C8FDD831A7D852382F48412F5C5D7A2D997",
        ["tbl-twice|PdfUA1"] = "CDF65080B00ED3FC56741811503D1F887397E6F4B6A9CD033583DFCA1CF77E82",
        ["img-twice|None"] = "71F6A595513901E0A97C3B4C3D68D3A46106DB99D96B4CC069AD140F933DEBD5",
        ["img-twice|PdfA2b"] = "7431F136F456BD74C21F967D6314EC81A4747A40BA3A3CE3A9CD6D1FB1B2585A",
        ["img-twice|PdfA2u"] = "E41E6CC794DAA62A250CB1B90C29D9F271567CC9E663C651A3C0FE099EE8C7A0",
        ["img-twice|PdfA2a"] = "3BB13A19C1F56C00806FCF9C4B2D97ACDB675ACD7EE0CA17E5FBF163A285D4EA",
        ["img-twice|PdfUA1"] = "BD2BFE8B262F035CDC1CD203FE51601E3399821F5835F8EB668C0D76FC185953",
        ["one-caption-image-and-table|None"] = "F72CFA7740137F23B28AF54777A18F090425E731A1452DA6301B5D06428F540F",
        ["one-caption-image-and-table|PdfA2b"] = "DD0CD8AEA235CCF150BE55E6F82BC83994455E3CE99D3B4E2A0D4D0C4E7DDC51",
        ["one-caption-image-and-table|PdfA2u"] = "B7DE3E8DD50E0F163C7ED2FDBB8A657714F69C23152D8B75BAE795EA42943F91",
        ["one-caption-image-and-table|PdfA2a"] = "DD8A5370D6E20C22F725BA4781B9F3632F26B3944FFA8C82684F64943CC51038",
        ["one-caption-image-and-table|PdfUA1"] = "2161833D9836F8938CED1E46625C7C9DF6F00E1FBB4FD76592891207FE47E387",
        ["one-caption-two-tables|None"] = "47193F46968BDB8897B2B78C4F193CE620AB3C09FC33B787423B0053ACD61D70",
        ["one-caption-two-tables|PdfA2b"] = "27082DAF9A6742407C38856EB97E4DEAF27932BDE0BD7D2F67AF48C46208073E",
        ["one-caption-two-tables|PdfA2u"] = "F8ACBCD657D41ECD92752BB0CF465B692A8880CCBBE3A408C0FDA986C59D6908",
        ["one-caption-two-tables|PdfA2a"] = "0FCED80C6CC38C804021436DFBF26C8FDD831A7D852382F48412F5C5D7A2D997",
        ["one-caption-two-tables|PdfUA1"] = "CDF65080B00ED3FC56741811503D1F887397E6F4B6A9CD033583DFCA1CF77E82",
        ["img-flow-and-artifact-block|None"] = "6C45399CB37090AC4486388EAC46DC5544172D6454486264688EA3B8ECD40B79",
        ["img-flow-and-artifact-block|PdfA2b"] = "322549861CB4680934E073FE03A0BB9C811D2F68343BE3742A0CEDA81EBBDC60",
        ["img-flow-and-artifact-block|PdfA2u"] = "56F27A0FE8632531151674C7A6A0A32C80A9EBA90EB9A314B617AC1DDF3E4D72",
        ["img-flow-and-artifact-block|PdfA2a"] = "024F39D7C26D342CC02FD644F162F4876CB766F111E59915FDBD81E8AD31C3D4",
        ["img-flow-and-artifact-block|PdfUA1"] = "5DD019EE60F8662593A261DE0C31F6FA8B3D58A4E0B0DEF6037DA73C4B5FB246",
        ["caption-run-anchor|None"] = "A06AA47FCA70B1FF7E3C7BF001EF148CB3FCDB7A87B0013F5C7FA153302F4B83",
        ["caption-run-anchor|PdfA2b"] = "61A3D67A9F376C5CD06095CFACE96904853761A0F20BFB00DF6AEBA563D4E012",
        ["caption-run-anchor|PdfA2u"] = "BB6C98697F811D2B297A0AC3CB5F3FFD24B835B80ACA56D725F7594E966938B7",
        ["caption-run-anchor|PdfA2a"] = "CEC58F165ED675DC3D5469D523E4A4DB57C71091FE0DC139EAA0E96F87BF4301",
        ["caption-run-anchor|PdfUA1"] = "77204CE79F71983018EB31929234CC4B3DFA5D17933171E227A480939D225F9B",
        ["caption-page-reference|None"] = "3C0904FDC6975FD54A24745F2775DD8A71EB97C0292B74C0DD3F5A2C7C843009",
        ["caption-page-reference|PdfA2b"] = "18924AFB7FB5E8A8BC0F198FA923CBBD42B0B4F20B1ED38F25B5803722F119CA",
        ["caption-page-reference|PdfA2u"] = "69B349C337A70A2074BDD2A4FF1F7976F483BDE0D22443B0B0760811C7FDC43A",
        ["caption-page-reference|PdfA2a"] = "613396BF05E1825164B7E5F5D70AD49862492DE9855B1CC16FF403065F04CDAE",
        // #550 and #587: re-recorded for a tagged link and a Figure BBox; without the box, main's value.
        ["caption-page-reference|PdfUA1"] = "38A97032B2324049B4F23A753BCD3222D8510D750CCEAE581D47DD028224CAFE",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["caption-heading-reference|None"] = "73630AC0C343D2A92D68D5E805C75C79934B0BFFD17CCDF93E835AB1B3FEA80D",
        ["caption-heading-reference|PdfA2b"] = "24DDF01BEDDC166F752DC300C0FE2EB653CAC7A86B2AE003A69A43A8275B5FE1",
        ["caption-heading-reference|PdfA2u"] = "83E77774CE9F716F9175D19950CDFA8B19B082E5B3BAD2ECE7F7D547F0798EFB",
        ["caption-heading-reference|PdfA2a"] = "89FAF6B5D3D0B8F9E597DEF6A45D9482FE51051888E40F42CD8F1CECD73FBA0F",
        // #550 and #587: re-recorded for a tagged link and a Figure BBox; without the box, main's value.
        ["caption-heading-reference|PdfUA1"] = "5F7E75A311D2F8E8E87F1E46411A382D11590421572A4683E9ED95290B978FF6",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["tbl-before-wrapper|None"] = "A763348E91B9770D03BC242FCAC954C63D2AA26C9EEF5B92112153C2FF300A78",
        ["tbl-before-wrapper|PdfA2b"] = "FB58FC963FD0D223A9B4EB7A3FEC60E2C32D195A9B60856DFEF3AD4B3A8DEBA2",
        ["tbl-before-wrapper|PdfA2u"] = "07B152E72E8459710A3AE5B1721ACB984BF474E27ADDC9BE424C56CD4F5B0DEE",
        ["tbl-before-wrapper|PdfA2a"] = "CB2657BEC53D3E38DF3B6DE08D40D905338FF98E2DD77132B22974D152F400F6",
        ["tbl-before-wrapper|PdfUA1"] = "4DD432E7BB3B768A51C615A53F794528721A196614B5203FAEB8E7C830273A98",
        ["tbl-in-flow-and-wrapper|None"] = "47193F46968BDB8897B2B78C4F193CE620AB3C09FC33B787423B0053ACD61D70",
        ["tbl-in-flow-and-wrapper|PdfA2b"] = "27082DAF9A6742407C38856EB97E4DEAF27932BDE0BD7D2F67AF48C46208073E",
        ["tbl-in-flow-and-wrapper|PdfA2u"] = "F8ACBCD657D41ECD92752BB0CF465B692A8880CCBBE3A408C0FDA986C59D6908",
        ["tbl-in-flow-and-wrapper|PdfA2a"] = "0FCED80C6CC38C804021436DFBF26C8FDD831A7D852382F48412F5C5D7A2D997",
        ["tbl-in-flow-and-wrapper|PdfUA1"] = "CDF65080B00ED3FC56741811503D1F887397E6F4B6A9CD033583DFCA1CF77E82",
        ["ref-heading-paragraph|None"] = "7494EABF41A15E332F962963B3FD6449386A7E029FAC4845A52ED2C186FDBC83",
        ["ref-heading-paragraph|PdfA2b"] = "840C0DD89CB313495362D53F225F56B4A50517455583876AD42AE6419202E84B",
        ["ref-heading-paragraph|PdfA2u"] = "F262551CC96A5BD9FD257FF5DB1A986ED132D87E545E87824A48511095988D4B",
        ["ref-heading-paragraph|PdfA2a"] = "00B58DCEAA33A71C681C9A9A9962E628E5517B48515461DD9E9395393BB62D00",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-paragraph|PdfUA1"] = "3D1C2E17DDB4A246624A33772AB202BF948F6A7F4633C5C60BD7FA5205BE8D50",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-heading-title|None"] = "31FF3B46E8D06E9D12904FE63497CC9436DD80951C8B9F2242D2DC3C019D9635",
        ["ref-heading-title|PdfA2b"] = "48DD912ABCE176D6DE396CAC872676EBDB51439AA6AB624A78B98F97A8B0E66C",
        ["ref-heading-title|PdfA2u"] = "9E0D8E920D0CEEC0E408B5429C5EB7EBA034754C18668E80DE42AE8F64C78F2C",
        ["ref-heading-title|PdfA2a"] = "B3EA33724F4F67AFAEBD5BCEF903C51852768DF6C01485D069903F0BC1123844",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-title|PdfUA1"] = "8A97D334D111CBD7AA6916C6B017D87AB48D01921A8B27C1D336355EE13DACB2",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-heading-table-cell|None"] = "5F4C817D27955D517BB7236B5BA84E4DE33EBB2CD0D5A83FB276621DD54597A7",
        ["ref-heading-table-cell|PdfA2b"] = "6F163E189371CFAA6BAAB6225C709FF227F881287D1B639150BACCD6B083E7D8",
        ["ref-heading-table-cell|PdfA2u"] = "866A0AC229017D9B5261EDA7E971833245CAC3F5AE56A350DAAD27E6A0154728",
        // #588: re-recorded; a word at the end of a line in a table cell ends with a space.
        ["ref-heading-table-cell|PdfA2a"] = "B81AFDC6E2DB966575A32060402DC2E34D757E62932109CFA72BFB64552685E5",
        // #550: re-recorded; under PDF/UA-1 a heading reference in a table cell now saves as a tagged link,
        // where main refused the document.
        // #588: re-recorded; a word at the end of a line in a table cell ends with a space.
        ["ref-heading-table-cell|PdfUA1"] = "76FF4B459912D80547131DD4918E51348919FE90DAAE1D470B38A95CC1AAAF33",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-heading-list-item|None"] = "8795D86709CC5EA779CED43C0537583AC315F87E7AC7769D83E23116CB2E70BF",
        ["ref-heading-list-item|PdfA2b"] = "45BFDBEC27A99D7089A147E9C053903CE677A9D28CFE322BED1F6A3038BB80B7",
        ["ref-heading-list-item|PdfA2u"] = "819F63BA854B4793E91F8711ABE5748CF9EF643A44E1F084D80193876B90F278",
        ["ref-heading-list-item|PdfA2a"] = "7D99F5F098EDEAA41DB675B6464EC84D3BE23A090DCD83BD04F75DFA2359E7BC",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-list-item|PdfUA1"] = "B06043E3B8ECD31DEDFA69D7720D18D56D16216332670DBC888E9C6985E26D02",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-heading-in-block|None"] = "E1C991FD8A9BDB9DD4A9BCBDDEE1D8DE155C1F26CC8DDD60A9C6C364B89E4251",
        ["ref-heading-in-block|PdfA2b"] = "BB0F1EFEBEEE9D0980164CA31A4D95004BBF52FB5CCD416C059FAFBCED0A8E56",
        ["ref-heading-in-block|PdfA2u"] = "75FADD7FED4BC4D1E5F158F5BB54B143FE0E5D9D24C4F3E2B16F27B08B75D434",
        ["ref-heading-in-block|PdfA2a"] = "45440CAFD6F7E231297A605F2D7CDD8FDEB2E38E0A47FA1C3E6C7ABEA4C03E7E",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-in-block|PdfUA1"] = "D9EE18FD4BBD26A4CAD7D6ACF9A47280396D49E23AD7124BA1C43217751151BB",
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
        ["ref-page-paragraph|None"] = "8D103775B5DC8B52775FCFDDC75F2F9DC5D4009ECC9EA8647C9BF65ED49B59C5",
        ["ref-page-paragraph|PdfA2b"] = "E564CC1B9B1EF5CA34586B197D9DF8BFB63FB8DE392FE360A9AF19B0BF9BD248",
        ["ref-page-paragraph|PdfA2u"] = "FAC2BFC350F0001BB8D9D8D2A23AB79D66D8908BF449DED2F558482B822DBAA0",
        ["ref-page-paragraph|PdfA2a"] = "0B3E51547ACC5F3EC90FA1436BBAB9D2FB5F92F2C0DCA53AD4EB922D922CD1A7",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-page-paragraph|PdfUA1"] = "1D04761755C334ADD3F9DEF0D6B938492265028B4D8F13019F727296E0B23E0A",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-page-captioned-table|None"] = "E1C18893684D3540D33AB7C12E285931F8A881FB91E521A2B70C4C3A97B34594",
        ["ref-page-captioned-table|PdfA2b"] = "498B624956B783A1DC00D4981157E2DEC5681EE8DDD0FDF6212910AACBA61F64",
        ["ref-page-captioned-table|PdfA2u"] = "458C61B2FDCCC566A284B930B1087559F718A5AC034DE20C2A217A52947BEE04",
        ["ref-page-captioned-table|PdfA2a"] = "2A852CD189E13651F71E2684CACB4969CF8348F28D8135EEF52C4CA011B74DA5",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-page-captioned-table|PdfUA1"] = "BDE7AAFB2D436CF5BB533222BADBECD27F5B5587A9ECDA31211B4FA5231D8815",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-page-captioned-image|None"] = "6F3503E8C88877A43EB4D1D3020139CEF765D03217762FEEC534ED01580FB135",
        ["ref-page-captioned-image|PdfA2b"] = "F265B0AE6C307BF456929D11A8D864C9460FBC2336A60F277618DA9702EAF4E3",
        ["ref-page-captioned-image|PdfA2u"] = "E2B33233C3B7CA8E3F523FF5CD830EFEF4B695C3E43C8D4B4E07AC49F565C826",
        ["ref-page-captioned-image|PdfA2a"] = "6EDFA2912190CA097574D21ED88DF2C09A3DE1376785C88CE85846FC7A01F22A",
        // #550 and #587: re-recorded for a tagged link and a Figure BBox; without the box, main's value.
        ["ref-page-captioned-image|PdfUA1"] = "FBC80C95522FE8F5E17E69C641A0D7C2EB8B0C1B186185937CF210FB9FD00FF3",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-page-captioned-list|None"] = "BA97B252145CC1155736C67377A42E447117DAA153580A6154EAF7818932E138",
        ["ref-page-captioned-list|PdfA2b"] = "888338905CA34CF86170EAF4565B7616770ECEB10123B148E866E9C4F7A40FBD",
        ["ref-page-captioned-list|PdfA2u"] = "9CB9B7D8BFD6DC4B185D309BE1B791ABE09B08CF373F26A49EBC30B07ED0ACD9",
        ["ref-page-captioned-list|PdfA2a"] = "ECCE305163A095CC85E2BF59E63CE92E740F48C958B09D1EC80ECC0456C43178",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-page-captioned-list|PdfUA1"] = "943930C27F60CD5939C3DAF8656B41CE0DC5D2BC8720BDDF08979B443129032F",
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
    private const string NumberedWithoutChapterLevelRecorded = "0E82098101C45A9A609C154B8AEA2E0CC8859EC147B15FC286D381630512923D";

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
