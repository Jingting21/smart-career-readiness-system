# smart-career-readiness-system
Final Year Project - Smart Career Exploration and Readiness Web System for University Students

## Career Explorer data setup

The web app reads occupational interests from SQL Server. Only the catalogue importer and source-dependent tests need the local O*NET files. The approved manifest, source metadata, validation reports and checksums are repository inputs. The raw archive and extracted tables are local inputs.

1. Use .NET 10 and EF Core tools 10.0. Configure the development DefaultConnection for the approved local SmartCareerDB. The import guard requires the original development server DESKTOP-N7746K8 and no pending migrations. A different machine requires an approved change to the guard.
2. Put the [O*NET 31.0 JSON archive](https://www.onetcenter.org/dl_files/database/db_31_0_json.zip) in `data/onet-31.0/db_31_0_json.zip`. Verify its SHA-256 against `smartcareer-175-career-approved-checksums.sha256` before extracting. Place the JSON files directly in `data/onet-31.0/raw/db_31_0_json/`, including `career_interest_types.json` and `level_scale_anchors.json` for tests. Keep the original bytes. The old unapproved selection CSV is unnecessary. The approved manifest and career validation report retain their exact CRLF bytes via Git -text attributes because the importer checks their SHA-256 hashes. Use --dataset-root data/related-fields for the related-fields importer.
3. Run from the repository root. Check that the dry run reports PASS, 175 careers and 1,050 CareerInterests before updating the verified development database.

```powershell
dotnet run --project SmartCareer.CatalogImport -- --dry-run
dotnet ef database update --project SmartCareer.Web
dotnet run --project SmartCareer.CatalogImport -- --import --confirm-database SmartCareerDB --confirm-server DESKTOP-N7746K8 --confirm-dataset "O*NET 31.0"
dotnet test SmartCareer.Web.Tests
```

The importer checks the approved manifest, archive hashes and extracted files. It inserts into an empty catalogue or adds missing data to an exact catalogue. Partial or conflicting interest data stops the import. A repeat should return AlreadyCurrent.

The six OI elements 1.B.1.a through 1.B.1.f represent Realistic, Investigative, Artistic, Social, Enterprising and Conventional in order. The filter includes each occupation where the selected area's rating equals the highest of its six ratings. It includes ties and uses no student scores. SmartCareer selected and reformatted a subset of the [O*NET 31.0 Database](https://www.onetcenter.org/license_db.html) by the U.S. Department of Labor, Employment and Training Administration under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). O*NET® is a USDOL/ETA trademark. USDOL/ETA has not endorsed these changes.
## Phase 2E.2 · Interest-based career exploration

The local development pilot ranks active occupations using the existing six-area Pearson correlation. The default list includes all careers with unrounded r ≥ 0.426. Best Fit starts at 0.729, Good Fit at 0.608 and Okay Fit at 0.426. The separate full baseline includes lower, zero and negative correlations. Both lists paginate after ranking and retain title and occupation-code tie breaks.

These [O*NET Mini-IP career-return criteria, Table 2](https://www.onetcenter.org/dl_files/IP_Career_Returns.pdf#page=9) describe interest correspondence. The boundary is provisional for SmartCareer's curated catalogue and Malaysian university students. Skills and Work Styles remain supplementary. The existing development, feature flag and loopback restrictions apply.

## Phase 2E.4 · Experimental three-factor recommendations

The completed assessment summary links to the integrated pilot for the latest verified, linked 63-answer submission. Interest-only results remain available separately. The pilot uses the existing Pearson candidate list, then compares student skills with occupational importance and three-response Work Styles sums with occupational impact. Both comparisons use Spearman correlation with average ranks. The two nonnumeric skill responses remain distinct and are excluded from both sides of the skill comparison.

PilotPolicy defines the provisional defaults of .426 minimum interest correlation, .050 maximum interest difference and 12 of 15 numeric skills. A career moves past its immediate predecessor only if both supplementary correlations are nonnegative and strictly stronger within the interest window. Missing occupational evidence locks the original position. Insufficient or constant student evidence restores the interest order. All qualifying careers remain available.

This is an experimental exploration aid. The parameters and ranking require evaluation with students. Correlations describe relative patterns and do not establish proficiency, suitability, readiness or probability of success. The development-only pilot gate applies to the results and details.

## Phase 2E.5B · Recommendation explanations

The reviewed explanation catalogue in SmartCareer.Web/Data/Catalogs/mini-ip-career-evidence-31.0.json is specific to the local Mini-IP 2016 snapshot and O*NET 31.0. Each of the 175 SOC codes has a core task ID, a relevant skill element ID and a short SmartCareer summary of the task. The activities array lists item numbers, relationship labels and supporting task IDs. A description flag identifies links also supported by the occupation description.

Direct means the occupation includes the activity itself. Related means a documented task overlaps in purpose or process but differs in context. Empty arrays mean the review established no specific activity link. The review used occupational descriptions and core task statements, with no keyword scoring. There are 10 direct and 62 related links across 68 occupations. The remaining 107 have task and skill evidence only. The links are editorial judgments and have not been independently validated.

The view uses saved responses and shows both favorable and conflicting preferences. It selects the two highest occupational Work Styles impacts and shows individual responses at the ends of each reported frequency range. Technical details include the source tasks, impact and importance values, and ranking calculations. The explanation catalogue does not enter candidate selection or ranking. If the source release or instrument changes, review every link against the new inputs before reuse.
