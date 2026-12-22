// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Layout.Elements.Table;

/// <summary>
/// The count of cells added to the rows of one table. A row holds this object and not the table, so
/// that a row someone keeps does not keep its table alive.
/// </summary>
internal sealed class TableVersion
{
    public int Value { get; set; }
}
