# Supported SOP Classes

> **Source:** <https://orthanc.uclouvain.be/hg/orthanc/raw-file/Orthanc-1.13.1/OrthancServer/Resources/DicomConformance.txt>  
> **Retrieved:** 2026-12-19 15:10 (Africa/Addis_Ababa, UTC+03:00)  
> **Content:** reproduced from the official Orthanc documentation; wording is not paraphrased.  
> **Note:** SCP and SCU listings of the same service are merged into one table; the SOP Class names and UIDs are exactly as published.

## Summary of the published lists

| Service | SOP Classes listed as SCP | SOP Classes listed as SCU |
| --- | --- | --- |
| C-Echo | 1 | 1 |
| C-Store | 200 (180 without a `RETIRED_`/`DRAFT_` prefix, 14 `RETIRED_`, 6 `DRAFT_`) | same list as C-Store SCP |
| C-Find | 3 | 2 (the Modality Worklist information model is SCP-only) |
| C-Move | 2 | 2 |
| C-Get | 2 | 2 |

## C-Echo

Source statement: "Orthanc supports the following SOP Classes as an SCP for
C-Echo" and, in the SCU section, "Orthanc supports the following SOP Classes
as an SCU for C-Echo". Both sections list the same single SOP Class.

| SOP Class name (as in source) | SOP Class UID | SCP | SCU |
| --- | --- | :-: | :-: |
| `VerificationSOPClass` | `1.2.840.10008.1.1` | yes | yes |

## C-Store (SCP)

Source statement: "Orthanc supports the following SOP Classes as an SCP for
C-Store". The list below is the complete published list, including the entries
carrying the `RETIRED_` and `DRAFT_` prefixes, which are reproduced verbatim.

| SOP Class name (as in source) | SOP Class UID | Source prefix | SCP | SCU |
| --- | --- | --- | :-: | :-: |
| `AcquisitionContextSRStorage` | `1.2.840.10008.5.1.4.1.1.88.71` | — | yes | yes |
| `AdvancedBlendingPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.8` | — | yes | yes |
| `AmbulatoryECGWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.1.3` | — | yes | yes |
| `ArterialPulseWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.5.1` | — | yes | yes |
| `AutorefractionMeasurementsStorage` | `1.2.840.10008.5.1.4.1.1.78.2` | — | yes | yes |
| `BasicStructuredDisplayStorage` | `1.2.840.10008.5.1.4.1.1.131` | — | yes | yes |
| `BasicTextSRStorage` | `1.2.840.10008.5.1.4.1.1.88.11` | — | yes | yes |
| `BasicVoiceAudioWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.4.1` | — | yes | yes |
| `BlendingSoftcopyPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.4` | — | yes | yes |
| `BodyPositionWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.8.1` | — | yes | yes |
| `BreastTomosynthesisImageStorage` | `1.2.840.10008.5.1.4.1.1.13.1.3` | — | yes | yes |
| `CArmPhotonElectronRadiationRecordStorage` | `1.2.840.10008.5.1.4.1.1.481.19` | — | yes | yes |
| `CArmPhotonElectronRadiationStorage` | `1.2.840.10008.5.1.4.1.1.481.13` | — | yes | yes |
| `CTDefinedProcedureProtocolStorage` | `1.2.840.10008.5.1.4.1.1.200.1` | — | yes | yes |
| `CTImageStorage` | `1.2.840.10008.5.1.4.1.1.2` | — | yes | yes |
| `CTPerformedProcedureProtocolStorage` | `1.2.840.10008.5.1.4.1.1.200.2` | — | yes | yes |
| `CardiacElectrophysiologyWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.3.1` | — | yes | yes |
| `ChestCADSRStorage` | `1.2.840.10008.5.1.4.1.1.88.65` | — | yes | yes |
| `ColonCADSRStorage` | `1.2.840.10008.5.1.4.1.1.88.69` | — | yes | yes |
| `ColorPaletteStorage` | `1.2.840.10008.5.1.4.39.1` | — | yes | yes |
| `ColorSoftcopyPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.2` | — | yes | yes |
| `CompositingPlanarMPRVolumetricPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.7` | — | yes | yes |
| `Comprehensive3DSRStorage` | `1.2.840.10008.5.1.4.1.1.88.34` | — | yes | yes |
| `ComprehensiveSRStorage` | `1.2.840.10008.5.1.4.1.1.88.33` | — | yes | yes |
| `ComputedRadiographyImageStorage` | `1.2.840.10008.5.1.4.1.1.1` | — | yes | yes |
| `ConfocalMicroscopyImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.8` | — | yes | yes |
| `ConfocalMicroscopyTiledPyramidalImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.9` | — | yes | yes |
| `ContentAssessmentResultsStorage` | `1.2.840.10008.5.1.4.1.1.90.1` | — | yes | yes |
| `CornealTopographyMapStorage` | `1.2.840.10008.5.1.4.1.1.82.1` | — | yes | yes |
| `DICONDE_EddyCurrentImageStorage` | `1.2.840.10008.5.1.4.1.1.601.1` | — | yes | yes |
| `DICONDE_EddyCurrentMultiframeImageStorage` | `1.2.840.10008.5.1.4.1.1.601.2` | — | yes | yes |
| `DICONDE_ThermographyImageStorage` | `1.2.840.10008.5.1.4.1.1.601.3` | — | yes | yes |
| `DICONDE_ThermographyMultiFrameImageStorage` | `1.2.840.10008.5.1.4.1.1.601.4` | — | yes | yes |
| `DICONDE_UltrasoundWaveformStorage` | `1.2.840.10008.5.1.4.1.1.601.5` | — | yes | yes |
| `DICOS_2DAITStorage` | `1.2.840.10008.5.1.4.1.1.501.4` | — | yes | yes |
| `DICOS_3DAITStorage` | `1.2.840.10008.5.1.4.1.1.501.5` | — | yes | yes |
| `DICOS_CTImageStorage` | `1.2.840.10008.5.1.4.1.1.501.1` | — | yes | yes |
| `DICOS_QuadrupoleResonanceStorage` | `1.2.840.10008.5.1.4.1.1.501.6` | — | yes | yes |
| `DICOS_ThreatDetectionReportStorage` | `1.2.840.10008.5.1.4.1.1.501.3` | — | yes | yes |
| `DeformableSpatialRegistrationStorage` | `1.2.840.10008.5.1.4.1.1.66.3` | — | yes | yes |
| `DermoscopicPhotographyImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.7` | — | yes | yes |
| `ElectromyogramWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.7.2` | — | yes | yes |
| `ElectrooculogramWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.7.3` | — | yes | yes |
| `EncapsulatedCDAStorage` | `1.2.840.10008.5.1.4.1.1.104.2` | — | yes | yes |
| `EncapsulatedMTLStorage` | `1.2.840.10008.5.1.4.1.1.104.5` | — | yes | yes |
| `EncapsulatedOBJStorage` | `1.2.840.10008.5.1.4.1.1.104.4` | — | yes | yes |
| `EncapsulatedPDFStorage` | `1.2.840.10008.5.1.4.1.1.104.1` | — | yes | yes |
| `EncapsulatedSTLStorage` | `1.2.840.10008.5.1.4.1.1.104.3` | — | yes | yes |
| `EnhancedCTImageStorage` | `1.2.840.10008.5.1.4.1.1.2.1` | — | yes | yes |
| `EnhancedContinuousRTImageStorage` | `1.2.840.10008.5.1.4.1.1.481.24` | — | yes | yes |
| `EnhancedMRColorImageStorage` | `1.2.840.10008.5.1.4.1.1.4.3` | — | yes | yes |
| `EnhancedMRImageStorage` | `1.2.840.10008.5.1.4.1.1.4.1` | — | yes | yes |
| `EnhancedPETImageStorage` | `1.2.840.10008.5.1.4.1.1.130` | — | yes | yes |
| `EnhancedRTImageStorage` | `1.2.840.10008.5.1.4.1.1.481.23` | — | yes | yes |
| `EnhancedSRStorage` | `1.2.840.10008.5.1.4.1.1.88.22` | — | yes | yes |
| `EnhancedUSVolumeStorage` | `1.2.840.10008.5.1.4.1.1.6.2` | — | yes | yes |
| `EnhancedXAImageStorage` | `1.2.840.10008.5.1.4.1.1.12.1.1` | — | yes | yes |
| `EnhancedXRFImageStorage` | `1.2.840.10008.5.1.4.1.1.12.2.1` | — | yes | yes |
| `EnhancedXRayRadiationDoseSRStorage` | `1.2.840.10008.5.1.4.1.1.88.76` | — | yes | yes |
| `ExtensibleSRStorage` | `1.2.840.10008.5.1.4.1.1.88.35` | — | yes | yes |
| `General32BitECGWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.1.4` | — | yes | yes |
| `GeneralAudioWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.4.2` | — | yes | yes |
| `GeneralECGWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.1.2` | — | yes | yes |
| `GenericImplantTemplateStorage` | `1.2.840.10008.5.1.4.43.1` | — | yes | yes |
| `GrayscalePlanarMPRVolumetricPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.6` | — | yes | yes |
| `GrayscaleSoftcopyPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.1` | — | yes | yes |
| `HangingProtocolStorage` | `1.2.840.10008.5.1.4.38.1` | — | yes | yes |
| `HeightMapSegmentationStorage` | `1.2.840.10008.5.1.4.1.1.66.8` | — | yes | yes |
| `HemodynamicWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.2.1` | — | yes | yes |
| `ImplantAssemblyTemplateStorage` | `1.2.840.10008.5.1.4.44.1` | — | yes | yes |
| `ImplantTemplateGroupStorage` | `1.2.840.10008.5.1.4.45.1` | — | yes | yes |
| `ImplantationPlanSRStorage` | `1.2.840.10008.5.1.4.1.1.88.70` | — | yes | yes |
| `IntraocularLensCalculationsStorage` | `1.2.840.10008.5.1.4.1.1.78.8` | — | yes | yes |
| `InventoryStorage` | `1.2.840.10008.5.1.4.1.1.201.1` | — | yes | yes |
| `KeratometryMeasurementsStorage` | `1.2.840.10008.5.1.4.1.1.78.3` | — | yes | yes |
| `KeyObjectSelectionDocumentStorage` | `1.2.840.10008.5.1.4.1.1.88.59` | — | yes | yes |
| `LabelMapSegmentationStorage` | `1.2.840.10008.5.1.4.1.1.66.7` | — | yes | yes |
| `LegacyConvertedEnhancedCTImageStorage` | `1.2.840.10008.5.1.4.1.1.2.2` | — | yes | yes |
| `LegacyConvertedEnhancedMRImageStorage` | `1.2.840.10008.5.1.4.1.1.4.4` | — | yes | yes |
| `LegacyConvertedEnhancedPETImageStorage` | `1.2.840.10008.5.1.4.1.1.128.1` | — | yes | yes |
| `LensometryMeasurementsStorage` | `1.2.840.10008.5.1.4.1.1.78.1` | — | yes | yes |
| `MRImageStorage` | `1.2.840.10008.5.1.4.1.1.4` | — | yes | yes |
| `MRSpectroscopyStorage` | `1.2.840.10008.5.1.4.1.1.4.2` | — | yes | yes |
| `MacularGridThicknessAndVolumeReportStorage` | `1.2.840.10008.5.1.4.1.1.79.1` | — | yes | yes |
| `MammographyCADSRStorage` | `1.2.840.10008.5.1.4.1.1.88.50` | — | yes | yes |
| `MediaStorageDirectoryStorage` | `1.2.840.10008.1.3.10` | — | yes | yes |
| `MicroscopyBulkSimpleAnnotationsStorage` | `1.2.840.10008.5.1.4.1.1.91.1` | — | yes | yes |
| `MultichannelRespiratoryWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.6.2` | — | yes | yes |
| `MultiframeGrayscaleByteSecondaryCaptureImageStorage` | `1.2.840.10008.5.1.4.1.1.7.2` | — | yes | yes |
| `MultiframeGrayscaleWordSecondaryCaptureImageStorage` | `1.2.840.10008.5.1.4.1.1.7.3` | — | yes | yes |
| `MultiframeSingleBitSecondaryCaptureImageStorage` | `1.2.840.10008.5.1.4.1.1.7.1` | — | yes | yes |
| `MultiframeTrueColorSecondaryCaptureImageStorage` | `1.2.840.10008.5.1.4.1.1.7.4` | — | yes | yes |
| `MultipleVolumeRenderingVolumetricPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.11` | — | yes | yes |
| `NuclearMedicineImageStorage` | `1.2.840.10008.5.1.4.1.1.20` | — | yes | yes |
| `OphthalmicAxialMeasurementsStorage` | `1.2.840.10008.5.1.4.1.1.78.7` | — | yes | yes |
| `OphthalmicOpticalCoherenceTomographyBscanVolumeAnalysisStorage` | `1.2.840.10008.5.1.4.1.1.77.1.5.8` | — | yes | yes |
| `OphthalmicOpticalCoherenceTomographyEnFaceImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.5.7` | — | yes | yes |
| `OphthalmicPhotography16BitImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.5.2` | — | yes | yes |
| `OphthalmicPhotography8BitImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.5.1` | — | yes | yes |
| `OphthalmicThicknessMapStorage` | `1.2.840.10008.5.1.4.1.1.81.1` | — | yes | yes |
| `OphthalmicTomographyImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.5.4` | — | yes | yes |
| `OphthalmicVisualFieldStaticPerimetryMeasurementsStorage` | `1.2.840.10008.5.1.4.1.1.80.1` | — | yes | yes |
| `ParametricMapStorage` | `1.2.840.10008.5.1.4.1.1.30` | — | yes | yes |
| `PatientRadiationDoseSRStorage` | `1.2.840.10008.5.1.4.1.1.88.73` | — | yes | yes |
| `PerformedImagingAgentAdministrationSRStorage` | `1.2.840.10008.5.1.4.1.1.88.75` | — | yes | yes |
| `PhotoacousticImageStorage` | `1.2.840.10008.5.1.4.1.1.6.3` | — | yes | yes |
| `PlannedImagingAgentAdministrationSRStorage` | `1.2.840.10008.5.1.4.1.1.88.74` | — | yes | yes |
| `PositronEmissionTomographyImageStorage` | `1.2.840.10008.5.1.4.1.1.128` | — | yes | yes |
| `ProcedureLogStorage` | `1.2.840.10008.5.1.4.1.1.88.40` | — | yes | yes |
| `ProtocolApprovalStorage` | `1.2.840.10008.5.1.4.1.1.200.3` | — | yes | yes |
| `PseudoColorSoftcopyPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.3` | — | yes | yes |
| `RTBeamsDeliveryInstructionStorage` | `1.2.840.10008.5.1.4.34.7` | — | yes | yes |
| `RTBeamsTreatmentRecordStorage` | `1.2.840.10008.5.1.4.1.1.481.4` | — | yes | yes |
| `RTBrachyApplicationSetupDeliveryInstructionStorage` | `1.2.840.10008.5.1.4.34.10` | — | yes | yes |
| `RTBrachyTreatmentRecordStorage` | `1.2.840.10008.5.1.4.1.1.481.6` | — | yes | yes |
| `RTDoseStorage` | `1.2.840.10008.5.1.4.1.1.481.2` | — | yes | yes |
| `RTImageStorage` | `1.2.840.10008.5.1.4.1.1.481.1` | — | yes | yes |
| `RTIonBeamsTreatmentRecordStorage` | `1.2.840.10008.5.1.4.1.1.481.9` | — | yes | yes |
| `RTIonPlanStorage` | `1.2.840.10008.5.1.4.1.1.481.8` | — | yes | yes |
| `RTPatientPositionAcquisitionInstructionStorage` | `1.2.840.10008.5.1.4.1.1.481.25` | — | yes | yes |
| `RTPhysicianIntentStorage` | `1.2.840.10008.5.1.4.1.1.481.10` | — | yes | yes |
| `RTPlanStorage` | `1.2.840.10008.5.1.4.1.1.481.5` | — | yes | yes |
| `RTRadiationRecordSetStorage` | `1.2.840.10008.5.1.4.1.1.481.16` | — | yes | yes |
| `RTRadiationSalvageRecordStorage` | `1.2.840.10008.5.1.4.1.1.481.17` | — | yes | yes |
| `RTRadiationSetDeliveryInstructionStorage` | `1.2.840.10008.5.1.4.1.1.481.21` | — | yes | yes |
| `RTRadiationSetStorage` | `1.2.840.10008.5.1.4.1.1.481.12` | — | yes | yes |
| `RTSegmentAnnotationStorage` | `1.2.840.10008.5.1.4.1.1.481.11` | — | yes | yes |
| `RTStructureSetStorage` | `1.2.840.10008.5.1.4.1.1.481.3` | — | yes | yes |
| `RTTreatmentPreparationStorage` | `1.2.840.10008.5.1.4.1.1.481.22` | — | yes | yes |
| `RTTreatmentSummaryRecordStorage` | `1.2.840.10008.5.1.4.1.1.481.7` | — | yes | yes |
| `RadiopharmaceuticalRadiationDoseSRStorage` | `1.2.840.10008.5.1.4.1.1.88.68` | — | yes | yes |
| `RawDataStorage` | `1.2.840.10008.5.1.4.1.1.66` | — | yes | yes |
| `RealWorldValueMappingStorage` | `1.2.840.10008.5.1.4.1.1.67` | — | yes | yes |
| `RespiratoryWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.6.1` | — | yes | yes |
| `RoboticArmRadiationStorage` | `1.2.840.10008.5.1.4.1.1.481.15` | — | yes | yes |
| `RoboticRadiationRecordStorage` | `1.2.840.10008.5.1.4.1.1.481.20` | — | yes | yes |
| `RoutineScalpElectroencephalogramWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.7.1` | — | yes | yes |
| `SecondaryCaptureImageStorage` | `1.2.840.10008.5.1.4.1.1.7` | — | yes | yes |
| `SegmentationStorage` | `1.2.840.10008.5.1.4.1.1.66.4` | — | yes | yes |
| `SegmentedVolumeRenderingVolumetricPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.10` | — | yes | yes |
| `SimplifiedAdultEchoSRStorage` | `1.2.840.10008.5.1.4.1.1.88.72` | — | yes | yes |
| `SleepElectroencephalogramWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.7.4` | — | yes | yes |
| `SpatialFiducialsStorage` | `1.2.840.10008.5.1.4.1.1.66.2` | — | yes | yes |
| `SpatialRegistrationStorage` | `1.2.840.10008.5.1.4.1.1.66.1` | — | yes | yes |
| `SpectaclePrescriptionReportStorage` | `1.2.840.10008.5.1.4.1.1.78.6` | — | yes | yes |
| `StereometricRelationshipStorage` | `1.2.840.10008.5.1.4.1.1.77.1.5.3` | — | yes | yes |
| `SubjectiveRefractionMeasurementsStorage` | `1.2.840.10008.5.1.4.1.1.78.4` | — | yes | yes |
| `SurfaceScanMeshStorage` | `1.2.840.10008.5.1.4.1.1.68.1` | — | yes | yes |
| `SurfaceScanPointCloudStorage` | `1.2.840.10008.5.1.4.1.1.68.2` | — | yes | yes |
| `SurfaceSegmentationStorage` | `1.2.840.10008.5.1.4.1.1.66.5` | — | yes | yes |
| `TomotherapeuticRadiationRecordStorage` | `1.2.840.10008.5.1.4.1.1.481.18` | — | yes | yes |
| `TomotherapeuticRadiationStorage` | `1.2.840.10008.5.1.4.1.1.481.14` | — | yes | yes |
| `TractographyResultsStorage` | `1.2.840.10008.5.1.4.1.1.66.6` | — | yes | yes |
| `TwelveLeadECGWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.1.1` | — | yes | yes |
| `UltrasoundImageStorage` | `1.2.840.10008.5.1.4.1.1.6.1` | — | yes | yes |
| `UltrasoundMultiframeImageStorage` | `1.2.840.10008.5.1.4.1.1.3.1` | — | yes | yes |
| `VLEndoscopicImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.1` | — | yes | yes |
| `VLMicroscopicImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.2` | — | yes | yes |
| `VLPhotographicImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.4` | — | yes | yes |
| `VLSlideCoordinatesMicroscopicImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.3` | — | yes | yes |
| `VLWholeSlideMicroscopyImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.6` | — | yes | yes |
| `VariableModalityLUTSoftcopyPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.12` | — | yes | yes |
| `VideoEndoscopicImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.1.1` | — | yes | yes |
| `VideoMicroscopicImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.2.1` | — | yes | yes |
| `VideoPhotographicImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.4.1` | — | yes | yes |
| `VisualAcuityMeasurementsStorage` | `1.2.840.10008.5.1.4.1.1.78.5` | — | yes | yes |
| `VolumeRenderingVolumetricPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.9` | — | yes | yes |
| `WaveformAcquisitionPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.9.100.2` | — | yes | yes |
| `WaveformAnnotationSRStorage` | `1.2.840.10008.5.1.4.1.1.88.77` | — | yes | yes |
| `WaveformPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.9.100.1` | — | yes | yes |
| `WideFieldOphthalmicPhotography3DCoordinatesImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.5.6` | — | yes | yes |
| `WideFieldOphthalmicPhotographyStereographicProjectionImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.5.5` | — | yes | yes |
| `XADefinedProcedureProtocolStorage` | `1.2.840.10008.5.1.4.1.1.200.7` | — | yes | yes |
| `XAPerformedProcedureProtocolStorage` | `1.2.840.10008.5.1.4.1.1.200.8` | — | yes | yes |
| `XAXRFGrayscaleSoftcopyPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.5` | — | yes | yes |
| `XRay3DAngiographicImageStorage` | `1.2.840.10008.5.1.4.1.1.13.1.1` | — | yes | yes |
| `XRay3DCraniofacialImageStorage` | `1.2.840.10008.5.1.4.1.1.13.1.2` | — | yes | yes |
| `XRayAngiographicImageStorage` | `1.2.840.10008.5.1.4.1.1.12.1` | — | yes | yes |
| `XRayRadiationDoseSRStorage` | `1.2.840.10008.5.1.4.1.1.88.67` | — | yes | yes |
| `XRayRadiofluoroscopicImageStorage` | `1.2.840.10008.5.1.4.1.1.12.2` | — | yes | yes |
| `RETIRED_HardcopyColorImageStorage` | `1.2.840.10008.5.1.1.30` | RETIRED | yes | yes |
| `RETIRED_HardcopyGrayscaleImageStorage` | `1.2.840.10008.5.1.1.29` | RETIRED | yes | yes |
| `RETIRED_NuclearMedicineImageStorage` | `1.2.840.10008.5.1.4.1.1.5` | RETIRED | yes | yes |
| `RETIRED_StandaloneCurveStorage` | `1.2.840.10008.5.1.4.1.1.9` | RETIRED | yes | yes |
| `RETIRED_StandaloneModalityLUTStorage` | `1.2.840.10008.5.1.4.1.1.10` | RETIRED | yes | yes |
| `RETIRED_StandaloneOverlayStorage` | `1.2.840.10008.5.1.4.1.1.8` | RETIRED | yes | yes |
| `RETIRED_StandalonePETCurveStorage` | `1.2.840.10008.5.1.4.1.1.129` | RETIRED | yes | yes |
| `RETIRED_StandaloneVOILUTStorage` | `1.2.840.10008.5.1.4.1.1.11` | RETIRED | yes | yes |
| `RETIRED_StoredPrintStorage` | `1.2.840.10008.5.1.1.27` | RETIRED | yes | yes |
| `RETIRED_UltrasoundImageStorage` | `1.2.840.10008.5.1.4.1.1.6` | RETIRED | yes | yes |
| `RETIRED_UltrasoundMultiframeImageStorage` | `1.2.840.10008.5.1.4.1.1.3` | RETIRED | yes | yes |
| `RETIRED_VLImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1` | RETIRED | yes | yes |
| `RETIRED_VLMultiframeImageStorage` | `1.2.840.10008.5.1.4.1.1.77.2` | RETIRED | yes | yes |
| `RETIRED_XRayAngiographicBiPlaneImageStorage` | `1.2.840.10008.5.1.4.1.1.12.3` | RETIRED | yes | yes |
| `DRAFT_RTBeamsDeliveryInstructionStorage` | `1.2.840.10008.5.1.4.34.1` | DRAFT | yes | yes |
| `DRAFT_SRAudioStorage` | `1.2.840.10008.5.1.4.1.1.88.2` | DRAFT | yes | yes |
| `DRAFT_SRComprehensiveStorage` | `1.2.840.10008.5.1.4.1.1.88.4` | DRAFT | yes | yes |
| `DRAFT_SRDetailStorage` | `1.2.840.10008.5.1.4.1.1.88.3` | DRAFT | yes | yes |
| `DRAFT_SRTextStorage` | `1.2.840.10008.5.1.4.1.1.88.1` | DRAFT | yes | yes |
| `DRAFT_WaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.1` | DRAFT | yes | yes |

### C-Store (SCU)

Source statement, reproduced verbatim:

> All the SOP Classes that are listed in the "Store SCP Conformance"
> (see above) section are available as an SCU for C-Store.

## C-Find

Source statements: "Orthanc supports the following SOP Classes as an SCP for
C-Find" (three entries) and "Orthanc supports the following SOP Classes as an
SCU for C-Find" (two entries: the Modality Worklist information model appears
only in the SCP list).

| SOP Class name (as in source) | SOP Class UID | SCP | SCU |
| --- | --- | :-: | :-: |
| `FINDPatientRootQueryRetrieveInformationModel` | `1.2.840.10008.5.1.4.1.2.1.1` | yes | yes |
| `FINDStudyRootQueryRetrieveInformationModel` | `1.2.840.10008.5.1.4.1.2.2.1` | yes | yes |
| `FINDModalityWorklistInformationModel` | `1.2.840.10008.5.1.4.31` | yes | no |

## C-Move

Source statements: "Orthanc supports the following SOP Classes as an SCP for
C-Move" and "Orthanc supports the following SOP Classes as an SCU for C-Move",
each listing the same two information models.

| SOP Class name (as in source) | SOP Class UID | SCP | SCU |
| --- | --- | :-: | :-: |
| `MOVEPatientRootQueryRetrieveInformationModel` | `1.2.840.10008.5.1.4.1.2.1.2` | yes | yes |
| `MOVEStudyRootQueryRetrieveInformationModel` | `1.2.840.10008.5.1.4.1.2.2.2` | yes | yes |

## C-Get

Source statements: "Orthanc supports the following SOP Classes as an SCP for
C-Get" and "Orthanc supports the following SOP Classes as an SCU for C-Get",
each listing the same two information models.

| SOP Class name (as in source) | SOP Class UID | SCP | SCU |
| --- | --- | :-: | :-: |
| `GETPatientRootQueryRetrieveInformationModel` | `1.2.840.10008.5.1.4.1.2.1.3` | yes | yes |
| `GETStudyRootQueryRetrieveInformationModel` | `1.2.840.10008.5.1.4.1.2.2.3` | yes | yes |

## Machine-readable index

[`sop-classes.csv`](sop-classes.csv) lists the same rows as the tables above,
one row per (service, role, SOP Class), for use in scripts or spreadsheets.
