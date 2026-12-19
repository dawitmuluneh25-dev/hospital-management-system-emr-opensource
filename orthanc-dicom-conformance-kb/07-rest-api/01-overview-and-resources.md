# REST API of Orthanc — Overview, resources and downloads

> **Source:** <https://orthanc.uclouvain.be/book/users/rest.html>  
> **Retrieved:** 2026-12-19 15:10 (Africa/Addis_Ababa, UTC+03:00)  
> **Content:** reproduced from the official Orthanc documentation; wording is not paraphrased.  
> **Note:** Part of the chapter "REST API of Orthanc". Section order and wording are unchanged.

## REST API chapters in this folder

| File | Content |
| --- | --- |
| [`01-overview-and-resources.md`](01-overview-and-resources.md) | Introduction, Windows cURL warning, upload, browsing and downloading resources |
| [`02-find-changes-deletion.md`](02-find-changes-deletion.md) | `/tools/find`, `/changes`, `/exports`, deletion |
| [`03-dicom-scu-operations.md`](03-dicom-scu-operations.md) | Orthanc peering over HTTP/HTTPS, C-Store, C-Echo, C-Move, C-Get, DIMSE status, C-Find query/retrieve |
| [`04-anonymization-and-modification.md`](04-anonymization-and-modification.md) | Anonymization and modification, further reading |
| [`rest-api-cheatsheet.md`](rest-api-cheatsheet.md) | The official cheat sheet of the REST API |
| [`advanced-rest-api.md`](advanced-rest-api.md) | Jobs, DICOM-ization, PDF/JPEG encapsulation, private tags, Prometheus |

# REST API of Orthanc

One of the major strengths of Orthanc lies in its built-in [RESTful
API](https://en.wikipedia.org/wiki/Representational_state_transfer),
that can be used to drive Orthanc from external applications,
independently of the programming language that is used to develop
these applications. The REST API of Orthanc gives a full programmatic
access to all the core features of Orthanc.

Importantly, Orthanc Explorer (the embedded administrative interface
of Orthanc) entirely resorts to this REST API for all its features.
This implies that anything that can be done through Orthanc Explorer,
can also be done through REST queries.

*Note:* All the examples are illustrated with the [cURL command-line
tool](https://curl.haxx.se/), but equivalent calls can be readily
transposed to any programming language that supports both HTTP and
JSON.

## Warning about using cURL from the Windows prompt

The examples on this page assume that the user is running a bash shell
on some GNU/Linux distribution. Such a shell has the major advantage
of having the possibility to use either single-quote or double-quotes
characters in order to group a set of characters (including spaces) as
a whole string.

Unfortunately, the default command-line prompt of Microsoft Windows
**doesn’t support single-quote characters**. If you copy/paste a cURL
command-line from this page that mixes single-quote and double-quotes,
it won’t work as such, and you’ll have to replace single-quotes by
double-quotes, and prefix the double-quotes by a backslash
character. For instance, consider the following command line that
works fine on GNU/Linux:

```
$ curl -v -X PUT http://localhost:8042/modalities/sample \
       -d '{"AET" : "ORTHANCC", "Host": "127.0.0.1", "Port": 2002}'
```

This call will **not** work on the Microsoft Windows prompt as it
contains single-quotes. You should adapt this command line as follows
to run it on Windows:

```
$ curl -v -X PUT http://localhost:8042/modalities/sample \
       -d "{\"AET\" : \"ORTHANCC\", \"Host\": \"127.0.0.1\", \"Port\": 2002}"
```

As an alternative, consider using a different Windows shell, for
instance [Windows PowerShell](https://fr.wikipedia.org/wiki/Windows_PowerShell) (some examples
of PowerShell can be found below on this page).

## Sending DICOM images

The upload of DICOM files is possible by querying the REST API using
the following syntax:

```
$ curl -X POST http://localhost:8042/instances --data-binary @CT.X.1.2.276.0.7230010.dcm
$ curl -X POST http://localhost:8042/instances --data-binary @multiple-files.zip
```

Orthanc will respond with a JSON file that contain information about
the location of the stored instance, such as:

```
{
  "ID" : "5d4a3991-8a265cb2-da669bea-d8c761af-4a77113a",
  "ParentPatient" : "69a957ab-57545037-ce9a492a-d0bd89c1-d7e2220d",
  "ParentSeries" : "87c81b2c-e9f92adf-2dc11d37-399b5214-37275cdb",
  "ParentStudy" : "1b1cc0c9-c0377071-78e8cd3a-2e382948-a243db42",
  "Path" : "/instances/5d4a3991-8a265cb2-da669bea-d8c761af-4a77113a",
  "Status" : "Success"
}
```

Note that in the case of curl, setting the `Expect` HTTP Header will
significantly [reduce the execution time of POST requests](https://stackoverflow.com/questions/463144/php-http-post-fails-when-curl-data-1024/463277#463277):

```
$ curl -X POST -H "Expect:" http://localhost:8042/instances --data-binary @CT.X.1.2.276.0.7230010.dcm
```

The code distribution of Orthanc contains a [sample Python script](https://orthanc.uclouvain.be/hg/orthanc/file/Orthanc-1.13.1/OrthancServer/Resources/Samples/ImportDicomFiles/ImportDicomFiles.py)
that recursively upload the content of some folder into Orthanc using
the REST API:

```
$ python ImportDicomFiles.py localhost 8042 ~/DICOM/
```

Starting with Orthanc 1.8.1, the source distribution of Orthanc
includes another Python script named `OrthancImport.py` that
provides more features than `ImportDicomFiles.py`. It can notably
import the content of `.zip`, `.tar.gz` or `.tar.bz2` archives
without having to uncompress them first. It also provides more
comprehensive command-line options. [Check this script out](https://orthanc.uclouvain.be/hg/orthanc/file/Orthanc-1.13.1/OrthancServer/Resources/Samples/ImportDicomFiles/OrthancImport.py).

If you are using Powershell (>= 3.0), you can use the following to send a single
Dicom instance to Orthanc:

```
# disabling the progress bar makes the Invoke-RestMethod call MUCH faster
$ProgressPreference = 'SilentlyContinue'

# upload it to Orthanc
$reply = Invoke-RestMethod http://localhost:8042/instances -Method POST -InFile CT.X.1.2.276.0.7230010.dcm

# display the result
Write-Host "The instance can be retrieved at http://localhost:8042$($reply.Path)"
```

## Accessing the content of Orthanc

Orthanc structures the stored DICOM resources using the “Patient,
Study, Series, Instance” model of the DICOM standard. Each DICOM
resource is associated with an [unique identifier](https://orthanc.uclouvain.be/book/faq/orthanc-ids.html#orthanc-ids).

### List all the DICOM resources

Here is how you would list all the DICOM resources that are stored in
your local Orthanc instance:

```
$ curl http://localhost:8042/patients
$ curl http://localhost:8042/studies
$ curl http://localhost:8042/series
$ curl http://localhost:8042/instances
```

Note that the result of this command is a [JSON file](https://en.wikipedia.org/wiki/Json) that contains an array of
resource identifiers. The JSON file format is lightweight and can be
parsed from almost any computer language.

### Accessing a patient

To access a single resource, add its identifier to the [URI](https://en.wikipedia.org/wiki/Uniform_resource_identifier). You
would for instance retrieve the main information about one patient as
follows:

```
$ curl http://localhost:8042/patients/dc65762c-f476e8b9-898834f4-2f8a5014-2599bc94
```

Here is a possible answer from Orthanc:

```
{
  "ID" : "07a6ec1c-1be5920b-18ef5358-d24441f3-10e926ea",
  "MainDicomTags" : {
     "OtherPatientIDs" : "(null)",
     "PatientBirthDate" : "0",
     "PatientID" : "000000185",
     "PatientName" : "Anonymous^Unknown",
     "PatientSex" : "O"
  },
  "Studies" : [ "9ad2b0da-a406c43c-6e0df76d-1204b86f-78d12c15" ],
  "Type" : "Patient"
}
```

This is once again a JSON file. Note how Orthanc gives you a summary
of the main DICOM tags that correspond to the patient level.

### Browsing from the patient down to the instance

The field `Studies` list all the DICOM studies that are associated
with the patient. So, considering the patient above, we would go down
in her DICOM hierarchy as follows:

```
$ curl http://localhost:8042/studies/9ad2b0da-a406c43c-6e0df76d-1204b86f-78d12c15
```

And Orthanc could answer:

```
{
  "ID" : "9ad2b0da-a406c43c-6e0df76d-1204b86f-78d12c15",
  "MainDicomTags" : {
     "AccessionNumber" : "(null)",
     "StudyDate" : "20120716",
     "StudyDescription" : "TestSUVce-TF",
     "StudyID" : "23848",
     "StudyInstanceUID" : "1.2.840.113704.1.111.7016.1342451220.40",
     "StudyTime" : "170728"
  },
  "ParentPatient" : "07a6ec1c-1be5920b-18ef5358-d24441f3-10e926ea",
  "Series" : [
     "6821d761-31fb55a9-031ebecb-ba7f9aae-ffe4ddc0",
     "2cc6336f-2d4ae733-537b3ca3-e98184b1-ba494b35",
     "7384c47e-6398f2a8-901846ef-da1e2e0b-6c50d598"
  ],
  "Type" : "Study"
}
```

The main DICOM tags are now those that are related to the study
level. It is possible to retrieve the identifier of the patient in the
`ParentPatient` field, which can be used to go upward the DICOM
hierarchy. But let us rather go down to the series level by using the
`Series` array. The next command would return information about one
of the three series that have just been reported:

```
$ curl http://localhost:8042/series/2cc6336f-2d4ae733-537b3ca3-e98184b1-ba494b35
```

Here is a possible answer:

```
{
  "ExpectedNumberOfInstances" : 45,
  "ID" : "2cc6336f-2d4ae733-537b3ca3-e98184b1-ba494b35",
  "Instances" : [
     "41bc3f74-360f9d10-6ae9ffa4-01ea2045-cbd457dd",
     "1d3de868-6c4f0494-709fd140-7ccc4c94-a6daa3a8",
     <...>
     "1010f80b-161b71c0-897ec01b-c85cd206-e669a3ea",
     "e668dcbf-8829a100-c0bd203b-41e404d9-c533f3d4"
  ],
  "MainDicomTags" : {
     "Manufacturer" : "Philips Medical Systems",
     "Modality" : "PT",
     "NumberOfSlices" : "45",
     "ProtocolName" : "CHU/Body_PET/CT___50",
     "SeriesDate" : "20120716",
     "SeriesDescription" : "[WB_CTAC] Body",
     "SeriesInstanceUID" : "1.3.46.670589.28.2.12.30.26407.37145.2.2516.0.1342458737",
     "SeriesNumber" : "587370",
     "SeriesTime" : "171121",
     "StationName" : "r054-svr"
  },
  "ParentStudy" : "9ad2b0da-a406c43c-6e0df76d-1204b86f-78d12c15",
  "Status" : "Complete",
  "Type" : "Series"
}
```

It can be seen that this series comes from a PET modality. Orthanc has
computed that this series should contain 45 instances.

So far, we have navigated from the patient level, to the study level,
and finally to the series level. There only remains the instance
level. Let us dump the content of one of the instances:

```
$ curl http://localhost:8042/instances/e668dcbf-8829a100-c0bd203b-41e404d9-c533f3d4
```

The instance contains the following information:

```
{
  "FileSize" : 70356,
  "FileUuid" : "3fd265f0-c2b6-41a2-ace8-ae332db63e06",
  "ID" : "e668dcbf-8829a100-c0bd203b-41e404d9-c533f3d4",
  "IndexInSeries" : 6,
  "MainDicomTags" : {
     "ImageIndex" : "6",
     "InstanceCreationDate" : "20120716",
     "InstanceCreationTime" : "171344",
     "InstanceNumber" : "6",
     "SOPInstanceUID" : "1.3.46.670589.28.2.15.30.26407.37145.3.2116.39.1342458737"
  },
  "ParentSeries" : "2cc6336f-2d4ae733-537b3ca3-e98184b1-ba494b35",
  "Type" : "Instance"
}
```

The instance has the index 6 in the parent series. The instance is
stored as a raw DICOM file of 70356 bytes. You would download this
DICOM file using the following command:

```
$ curl http://localhost:8042/instances/e668dcbf-8829a100-c0bd203b-41e404d9-c533f3d4/file > Instance.dcm
```

### Accessing the DICOM fields of an instance as a JSON file

When one gets to the instance level, you can retrieve the hierarchy of
all the DICOM tags of this instance as a JSON file:

```
$ curl http://localhost:8042/instances/e668dcbf-8829a100-c0bd203b-41e404d9-c533f3d4/simplified-tags
```

Here is a excerpt of the Orthanc answer:

```
{
  "ACR_NEMA_2C_VariablePixelDataGroupLength" : "57130",
  "AccessionNumber" : null,
  "AcquisitionDate" : "20120716",
  "AcquisitionDateTime" : "20120716171219",
  "AcquisitionTime" : "171219",
  "ActualFrameDuration" : "3597793",
  "AttenuationCorrectionMethod" : "CTAC-SG",
  <...>
  "PatientID" : "000000185",
  "PatientName" : "Anonymous^Unknown",
  "PatientOrientationCodeSequence" : [
     {
        "CodeMeaning" : "recumbent",
        "CodeValue" : "F-10450",
        "CodingSchemeDesignator" : "99SDM",
        "PatientOrientationModifierCodeSequence" : [
           {
              "CodeMeaning" : "supine",
              "CodeValue" : "F-10340",
              "CodingSchemeDesignator" : "99SDM"
           }
        ]
     }
  ],
  <...>
  "StudyDescription" : "TestSUVce-TF",
  "StudyID" : "23848",
  "StudyInstanceUID" : "1.2.840.113704.1.111.7016.1342451220.40",
  "StudyTime" : "171117",
  "TypeOfDetectorMotion" : "NONE",
  "Units" : "BQML",
  "Unknown" : null,
  "WindowCenter" : "1.496995e+04",
  "WindowWidth" : "2.993990e+04"
}
```

If you need more detailed information about the type of the variables
or if you wish to use the hexadecimal indexes of DICOM tags, you are
free to use the following URL:

```
$ curl http://localhost:8042/instances/e668dcbf-8829a100-c0bd203b-41e404d9-c533f3d4/tags
```

### Accessing the raw DICOM fields of an instance

You also have the opportunity to access the raw value of the DICOM
tags of an instance, without going through a JSON file. Here is how
you would find the Patient Name of the instance:

```
$ curl http://localhost:8042/instances/e668dcbf-8829a100-c0bd203b-41e404d9-c533f3d4/content/0010-0010
Anonymous^Unknown
```

The list of all the available tags for this instance can also be retrieved easily:

```
$ curl http://localhost:8042/instances/e668dcbf-8829a100-c0bd203b-41e404d9-c533f3d4/content
```

It is also possible to recursively explore the sequences of tags:

```
$ curl http://localhost:8042/instances/e668dcbf-8829a100-c0bd203b-41e404d9-c533f3d4/content/0008-1250/0/0040-a170/0/0008-0104
For Attenuation Correction
```

The command above has opened the “0008-1250” tag that is a DICOM
sequence, taken its first child, opened its “0040-a170” tag that is
also a sequence, taken the first child of this child, and returned the
“0008-0104” DICOM tag.

### Downloading images

As [explained above](https://orthanc.uclouvain.be/book/users/rest.html#browsing-hierarchy), the raw DICOM file
corresponding to a single instance can be retrieved as follows:

```
$ curl http://localhost:8042/instances/609665c0-c5198aa2-8632476b-a00e0de0-e9075d94/file > Instance.dcm
```

It is also possible to download a preview PNG image that corresponds
to some DICOM instance:

```
$ curl http://localhost:8042/instances/609665c0-c5198aa2-8632476b-a00e0de0-e9075d94/preview > Preview.png
```

The resulting image will be a standard graylevel PNG image (with 8
bits per pixel) that can be opened by any painting software. The
dynamic range of the pixel data is stretched to the [0..255] range.
An equivalent JPEG image can be downloaded by setting the [HTTP header](https://en.wikipedia.org/wiki/List_of_HTTP_header_fields)
`Accept` to `image/jpeg`. By default, the jpeg quality is set to
90% but this can be specified in the url:

```
$ curl -H 'Accept: image/jpeg' http://localhost:8042/instances/609665c0-c5198aa2-8632476b-a00e0de0-e9075d94/preview > Preview.jpg
$ curl -H 'Accept: image/jpeg' http://localhost:8042/instances/609665c0-c5198aa2-8632476b-a00e0de0-e9075d94/preview?quality=80 > Preview80.jpg
```

If you don’t want to stretch the dynamic range, and create a 8bpp or
16bpp PNG image, you can use the following URIs:

```
$ curl http://localhost:8042/instances/609665c0-c5198aa2-8632476b-a00e0de0-e9075d94/image-uint8 > full-8.png
$ curl http://localhost:8042/instances/609665c0-c5198aa2-8632476b-a00e0de0-e9075d94/image-uint16 > full-16.png
```

In these images, the values are cropped to the maximal value that can
be encoded by the target image format. The
`/instances/{...}/image-int16` is available as well to download
signed DICOM pixel data.

Since Orthanc 1.4.2, it is also possible to download such images in
the generic [PAM format](https://en.wikipedia.org/wiki/Netpbm#PAM_graphics_format):

```
$ curl -H 'Accept: image/x-portable-arbitrarymap' http://localhost:8042/instances/609665c0-c5198aa2-8632476b-a00e0de0-e9075d94/image-uint16 > full-16.pam
```

Users of Matlab or Octave can find related information [in the
dedicated section](https://orthanc.uclouvain.be/book/faq/matlab.html#matlab).

### Downloading decoded images from Python

Starting with Orthanc 1.11.0, it is possible to immediately download
DICOM instances and DICOM series as numpy arrays (even if they use a
compressed transfer syntax). This is especially useful for the
integration within AI (artificial intelligence) pipelines. Here is a
sample call:

```
import io
import numpy
import requests

r = requests.get('https://orthanc.uclouvain.be/demo/instances/6582b1c0-292ad5ab-ba0f088f-f7a1766f-9a29a54f/numpy')
r.raise_for_status()

image = numpy.load(io.BytesIO(r.content))
print(image.shape)  # (1, 358, 512, 1)
```

The downloaded numpy array for one single DICOM instance contains
floating-point values, and has a shape of `(1, height, width, 1)` if
the corresponding instance is grayscale, or `(1, height, width, 3)`
if the instance has colors (e.g. in ultrasound images). If applicable,
the `Rescale Slope (0028,1053)` and `Rescale Intercept
(0028,1052)` DICOM tags are applied to the floating-point values.

Similarly, this feature is available at the series level:

```
import io
import numpy
import requests

r = requests.get('https://orthanc.uclouvain.be/demo/series/dc0216d2-a406a5ad-31ef7a78-113ae9d9-29939f9e/numpy')
r.raise_for_status()

image = numpy.load(io.BytesIO(r.content))
print(image.shape)  # (100, 256, 256, 1)
```

As can be seen, in the case of a DICOM series, the first dimension of
the resulting numpy array corresponds to the depth of the series
(i.e. to its number of 2D slices).

Some options are available for these `/instances/.../numpy` and
`/series/.../numpy` routes:

- `?compress=1` will return a `.npz` compressed numpy archive
  instead of a plain `.npy` numpy array. This can be used to reduce
  the network bandwidth. In such a case, the array of interest is
  named `arr_0` in the `.npz` archive, e.g.:

  ```
print(image['arr_0'].shape)
```
- `?rescale=0` will skip the conversion to floating-point values,
  and will not apply the rescale slope/intercept. This can be useful
  to reduce the network bandwidth or to receive the original integer
  values of the voxels.

### Downloading studies

All instances of a study can be retrieved as a zip file as follows:

```
$ curl http://localhost:8042/studies/6b9e19d9-62094390-5f9ddb01-4a191ae7-9766b715/archive > Study.zip
```

It is also possible to download a zipped DICOMDIR through:

```
$ curl http://localhost:8042/studies/6b9e19d9-62094390-5f9ddb01-4a191ae7-9766b715/media > Study.zip
```

### Downloading PDF or videos

Given a DICOM instance that embeds a PDF file (typically, one instance
whose SOP Class UID is `1.2.840.10008.5.1.4.1.1.104.1` -
Encapsulated PDF Storage), the PDF content can be downloaded as
follows:

```
$ curl http://localhost:8042/instances/1915e0cc-c2c1a0fc-12cdd7f5-3ba32114-a97c2c9b/content/0042,0011 > sample.pdf
```

This corresponds to downloading the raw DICOM tag “Encapsulated
Document” (0042,0011). Beware that the last byte of the downloaded
file might correspond to one padding byte, if the source PDF had an
odd number of bytes.

Similarly, if you know that a DICOM instance [embeds a video](https://orthanc.uclouvain.be/book/faq/video.html#videos) (which can be tested by checking the [value of the
metadata](https://orthanc.uclouvain.be/book/faq/features.html#metadata-core) corresponding to its transfer syntax UID),
the raw video can be downloaded as follows:

```
$ curl http://localhost:8042/instances/e465dd27-83c96343-96848735-7035a133-1facf1a0/frames/0/raw > sample.mp4
```
