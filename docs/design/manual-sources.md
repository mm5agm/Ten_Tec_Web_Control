# Where the manuals came from

The PDFs in `docs/manuals` are not committed (see `.gitignore`). This list says where each came from, so they can be fetched again. Downloaded 2026-12-22.

## Pegasus (Model 550)

Page: https://www.tentec.com/ten-tec-550-pegasus/

| File | URL |
|---|---|
| 550PRG2.pdf (Programmer's Reference Guide, 2nd ed.) | http://www.tentec.com/wp-content/uploads/2016/05/550PRG2.pdf |
| tt_550_manual.pdf | http://www.tentec.com/wp-content/uploads/2016/05/tt_550_manual.pdf |
| tt_550_logging_software_instructions.pdf | http://www.tentec.com/wp-content/uploads/2016/05/tt_550_logging_software_instructions.pdf |
| 550_AMnotes.pdf | http://www.tentec.com/wp-content/uploads/2017/02/550_AMnotes.pdf |
| GUI_History.pdf | http://www.tentec.com/wp-content/uploads/2017/02/GUI_History.pdf |
| 550Hist.pdf (firmware notes) | http://www.tentec.com/wp-content/uploads/2017/02/550Hist.pdf |

Not downloaded: GUI software v2.01/v2.03/v2.04 and firmware v1.201 (zips, listed on the page). The 60 m note (`550operation_on_60_meters_with_TT_Xcvrs.pdf`) is an empty file on Ten-Tec's server.

## Jupiter (Model 538)

Page: https://www.tentec.com/ten-tec-538-jupiter/

| File | URL |
|---|---|
| 538prg Rev 1p1.pdf (Programmer's Reference Guide, Rev 1.1, inside 538prg1p1.zip) | http://www.tentec.com/wp-content/uploads/2016/05/538prg1p1.zip |
| TEN-TEC_Jupiter538_user.pdf | http://www.tentec.com/wp-content/uploads/2016/05/TEN-TEC_Jupiter538_user.pdf |
| 538_CW_personality_manual_addendum_74443_new_rigs.pdf | http://www.tentec.com/wp-content/uploads/2016/05/538_CW_personality_manual_addendum_74443_new_rigs.pdf |
| 538_manual_addendum_74419_v3_for_MP538K_BL538K.pdf | http://www.tentec.com/wp-content/uploads/2016/05/538_manual_addendum_74419_v3_for_MP538K_BL538K.pdf |
| tt_538_GUI_instructions.pdf | http://www.tentec.com/wp-content/uploads/2016/05/tt_538_GUI_instructions.pdf |
| tt_538_PLD_update_9-10-08.pdf | http://www.tentec.com/wp-content/uploads/2016/05/tt_538_PLD_update_9-10-08.pdf |
| 538tuner.pdf | http://www.tentec.com/wp-content/uploads/2017/02/538tuner.pdf |
| 74421_Model_538_Blue_Screen_Modification.pdf | http://www.tentec.com/wp-content/uploads/2016/05/74421_Model_538_Blue_Screen_Modification.pdf |
| 538_AMnotes.pdf (saved as AMnotes.pdf on the site) | http://www.tentec.com/wp-content/uploads/2017/02/AMnotes.pdf |
| txrolloff.pdf | http://www.tentec.com/wp-content/uploads/2017/02/txrolloff.pdf |
| 538Hist.pdf (firmware notes) | http://www.tentec.com/wp-content/uploads/2017/02/538Hist.pdf |

`Jupiter 538 Programmers Reference Guide.pdf` is an older copy of the same Rev 1.1 guide, taken from YWC's docs/manuals (where it was misnamed "Pegasus 538"). Its text differs only slightly from Ten-Tec's copy.

Not downloaded: setup v1.29 and v1.33, JupiterUpdateB_Nov_2008.zip (programs and firmware). Empty on Ten-Tec's server: 538README.TXT, tt_538_CW_302_remote_interaction.pdf, tt_538_operation_60m_w_TTXcvrs.pdf.

## Other places worth knowing

- All Ten-Tec manuals: https://www.tentec.com/category/product-documentation/ and https://www.tentec.com/obsolete-product-documentation-list/
- Orion 565/566 programmer's guide (says its commands are like the Pegasus and Jupiter ones): found at ure.es during a web search.
- Pegasus logging file interface note: https://www.qsl.net/tentec/pegasus
- Hamlib has Ten-Tec backends (`rigs/tentec/`, e.g. tt550.c, tt538.c) for reply formats the guides leave out.
